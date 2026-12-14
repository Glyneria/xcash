using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Fido2NetLib;
using Fido2NetLib.Objects;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using PhilippineWallet.Contracts;
using PhilippineWallet.Domain;
using PhilippineWallet.Infrastructure;

namespace PhilippineWallet.Api.Controllers;

[ApiController]
[Route("api/v1/auth/passkeys")]
public sealed class PasskeyController(
    UserManager<IdentityUser> users,
    SignInManager<IdentityUser> signIn,
    WalletDbContext db,
    Fido2 fido2) : ControllerBase
{
    [HttpGet]
    [Authorize]
    public async Task<IActionResult> List()
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Unauthorized();
        var credentials = await db.PasskeyCredentials
            .Where(x => x.UserId == user.Id && !x.Revoked)
            .OrderByDescending(x => x.CreatedAtUtc)
            .Select(x => new { x.Id, name = x.Name ?? "Passkey", x.CreatedAtUtc, x.LastUsedAtUtc })
            .ToListAsync();
        return Ok(new ApiResult<object>(true, credentials, HttpContext.TraceIdentifier));
    }

    [HttpPost("register/options")]
    [Authorize]
    public async Task<IActionResult> RegistrationOptions()
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Unauthorized();

        var existing = await db.PasskeyCredentials
            .Where(x => x.UserId == user.Id && !x.Revoked)
            .Select(x => x.CredentialId)
            .ToListAsync();

        var descriptors = existing.Select(id =>
            new PublicKeyCredentialDescriptor(WebEncoders.Base64UrlDecode(id))).ToList();
        var userHandle = SHA256.HashData(Encoding.UTF8.GetBytes(user.Id));

        var options = fido2.RequestNewCredential(new RequestNewCredentialParams
        {
            User = new Fido2User
            {
                Id = userHandle,
                Name = user.Email ?? user.UserName ?? user.Id,
                DisplayName = user.Email ?? user.UserName ?? "Xcash account"
            },
            ExcludeCredentials = descriptors,
            AuthenticatorSelection = new AuthenticatorSelection
            {
                ResidentKey = ResidentKeyRequirement.Required,
                UserVerification = UserVerificationRequirement.Required
            },
            AttestationPreference = AttestationConveyancePreference.None
        });

        var challenge = new PasskeyChallenge
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            Purpose = "registration",
            Challenge = Convert.ToHexString(options.Challenge),
            OriginalOptionsJson = JsonSerializer.Serialize(options),
            ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(5)
        };
        db.PasskeyChallenges.Add(challenge);
        await db.SaveChangesAsync();

        return Ok(new ApiResult<object>(true, new
        {
            challengeId = challenge.Id,
            options
        }, HttpContext.TraceIdentifier));
    }

    [HttpPost("register/verify")]
    [Authorize]
    public async Task<IActionResult> RegisterVerify(PasskeyRegisterRequest request)
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Unauthorized();
        if (!Guid.TryParse(request.ChallengeId, out var challengeId))
            return BadRequest(new { errorCode = "INVALID_PASSKEY_CHALLENGE", title = "Invalid passkey challenge" });

        var challenge = await db.PasskeyChallenges.SingleOrDefaultAsync(x => x.Id == challengeId);
        if (challenge is null || challenge.Used || challenge.UserId != user.Id || challenge.Purpose != "registration" || challenge.ExpiresAtUtc <= DateTimeOffset.UtcNow)
            return BadRequest(new { errorCode = "INVALID_OR_EXPIRED_PASSKEY_CHALLENGE", title = "Passkey challenge expired" });

        var consumed = await db.PasskeyChallenges
            .Where(x => x.Id == challengeId && x.UserId == user.Id && x.Purpose == "registration"
                && !x.Used && x.ExpiresAtUtc > DateTimeOffset.UtcNow)
            .ExecuteUpdateAsync(updates => updates.SetProperty(x => x.Used, true));
        if (consumed != 1)
            return BadRequest(new { errorCode = "INVALID_OR_EXPIRED_PASSKEY_CHALLENGE", title = "Passkey challenge expired" });

        var originalOptions = JsonSerializer.Deserialize<CredentialCreateOptions>(challenge.OriginalOptionsJson);
        var attestation = JsonSerializer.Deserialize<AuthenticatorAttestationRawResponse>(request.Attestation.GetRawText());
        if (originalOptions is null || attestation is null)
            return BadRequest(new { errorCode = "INVALID_PASSKEY_RESPONSE", title = "Invalid passkey response" });

        try
        {
            var result = await fido2.MakeNewCredentialAsync(new MakeNewCredentialParams
            {
                AttestationResponse = attestation,
                OriginalOptions = originalOptions,
                IsCredentialIdUniqueToUserCallback = async (parameters, cancellationToken) =>
                    !await db.PasskeyCredentials.AnyAsync(x => x.CredentialId == WebEncoders.Base64UrlEncode(parameters.CredentialId), cancellationToken)
            });

            var credentialId = WebEncoders.Base64UrlEncode(result.Id);
            db.PasskeyCredentials.Add(new PasskeyCredential
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                CredentialId = credentialId,
                PublicKey = result.PublicKey,
                SignCounter = result.SignCount,
                Name = string.IsNullOrWhiteSpace(request.Name) ? "Passkey" : request.Name.Trim(),
                CreatedAtUtc = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync();

            return Ok(new ApiResult<object>(true, new { credentialId, name = request.Name }, HttpContext.TraceIdentifier));
        }
        catch (Fido2VerificationException exception)
        {
            return BadRequest(new { errorCode = "PASSKEY_VERIFICATION_FAILED", title = "Passkey verification failed", detail = exception.Message });
        }
    }

    [HttpDelete("{credentialId}")]
    [Authorize]
    public async Task<IActionResult> Delete(Guid credentialId)
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Unauthorized();
        var credential = await db.PasskeyCredentials.SingleOrDefaultAsync(x => x.Id == credentialId && x.UserId == user.Id);
        if (credential is null) return NotFound();
        credential.Revoked = true;
        await db.SaveChangesAsync();
        return Ok(new ApiResult<object>(true, new { revoked = true }, HttpContext.TraceIdentifier));
    }

    [HttpPost("assertion/options")]
    [AllowAnonymous]
    public async Task<IActionResult> AssertionOptions(PasskeyChallengeRequest request)
    {
        IdentityUser? user = null;
        var emailProvided = !string.IsNullOrWhiteSpace(request.Email);
        if (emailProvided)
            user = await users.FindByEmailAsync(request.Email!.Trim().ToLowerInvariant());

        var options = fido2.GetAssertionOptions(new GetAssertionOptionsParams
        {
            // Discoverable credentials keep this response independent of whether
            // the submitted email exists or has any registered passkeys.
            AllowedCredentials = [],
            UserVerification = UserVerificationRequirement.Required
        });

        var challenge = new PasskeyChallenge
        {
            Id = Guid.NewGuid(),
            UserId = user?.Id ?? (emailProvided ? string.Empty : null),
            Purpose = "assertion",
            Challenge = Convert.ToHexString(options.Challenge),
            OriginalOptionsJson = JsonSerializer.Serialize(options),
            ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(5)
        };
        db.PasskeyChallenges.Add(challenge);
        await db.SaveChangesAsync();

        return Ok(new ApiResult<object>(true, new { challengeId = challenge.Id, options }, HttpContext.TraceIdentifier));
    }

    [HttpPost("assertion/verify")]
    [AllowAnonymous]
    public async Task<IActionResult> AssertionVerify(PasskeyLoginRequest request)
    {
        if (!Guid.TryParse(request.ChallengeId, out var challengeId))
            return BadRequest(new { errorCode = "INVALID_PASSKEY_CHALLENGE", title = "Invalid passkey challenge" });
        var challenge = await db.PasskeyChallenges.SingleOrDefaultAsync(x => x.Id == challengeId);
        if (challenge is null || challenge.Used || challenge.Purpose != "assertion" || challenge.ExpiresAtUtc <= DateTimeOffset.UtcNow)
            return BadRequest(new { errorCode = "INVALID_OR_EXPIRED_PASSKEY_CHALLENGE", title = "Passkey challenge expired" });

        var assertion = JsonSerializer.Deserialize<AuthenticatorAssertionRawResponse>(request.Assertion.GetRawText());
        var originalOptions = JsonSerializer.Deserialize<AssertionOptions>(challenge.OriginalOptionsJson);
        if (assertion is null || originalOptions is null)
            return BadRequest(new { errorCode = "INVALID_PASSKEY_RESPONSE", title = "Invalid passkey response" });

        var credentialId = WebEncoders.Base64UrlEncode(WebEncoders.Base64UrlDecode(assertion.Id));
        var credential = await db.PasskeyCredentials
            .SingleOrDefaultAsync(x => x.CredentialId == credentialId && !x.Revoked);
        if (credential is null)
            return Unauthorized(new { errorCode = "PASSKEY_NOT_FOUND", title = "Passkey not found" });

        var user = await users.FindByIdAsync(credential.UserId);
        if (user is null)
            return Unauthorized(new { errorCode = "PASSKEY_USER_NOT_FOUND", title = "Account not found" });

        var consumed = await db.PasskeyChallenges
            .Where(x => x.Id == challengeId && x.Purpose == "assertion" && !x.Used
                && x.ExpiresAtUtc > DateTimeOffset.UtcNow
                && (x.UserId == null || x.UserId == credential.UserId))
            .ExecuteUpdateAsync(updates => updates.SetProperty(x => x.Used, true));
        if (consumed != 1)
            return BadRequest(new { errorCode = "INVALID_OR_EXPIRED_PASSKEY_CHALLENGE", title = "Passkey challenge expired" });

        try
        {
            var result = await fido2.MakeAssertionAsync(new MakeAssertionParams
            {
                AssertionResponse = assertion,
                OriginalOptions = originalOptions,
                StoredPublicKey = credential.PublicKey,
                StoredSignatureCounter = credential.SignCounter,
                IsUserHandleOwnerOfCredentialIdCallback = async (parameters, cancellationToken) =>
                {
                    var credentialForHandle = await db.PasskeyCredentials
                        .SingleOrDefaultAsync(x => x.CredentialId == WebEncoders.Base64UrlEncode(parameters.CredentialId), cancellationToken);
                    if (credentialForHandle is null) return false;
                    var expected = SHA256.HashData(Encoding.UTF8.GetBytes(credentialForHandle.UserId));
                    return parameters.UserHandle.SequenceEqual(expected);
                }
            });

            credential.SignCounter = result.SignCount;
            credential.LastUsedAtUtc = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
            await signIn.SignInAsync(user, isPersistent: false);

            return Ok(new ApiResult<object>(true, new { authenticated = true }, HttpContext.TraceIdentifier));
        }
        catch (Fido2VerificationException exception)
        {
            return Unauthorized(new { errorCode = "PASSKEY_VERIFICATION_FAILED", title = "Passkey verification failed", detail = exception.Message });
        }
    }
}
