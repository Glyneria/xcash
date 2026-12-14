using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PhilippineWallet.Contracts;
using PhilippineWallet.Domain;
using PhilippineWallet.Infrastructure;

namespace PhilippineWallet.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController(
    UserManager<IdentityUser> users,
    SignInManager<IdentityUser> signIn,
    WalletDbContext db) : ControllerBase
{
    [HttpPost("register")]
    [AllowAnonymous]
    public async Task<IActionResult> Register(RegisterRequest request)
    {
        var normalizedMobile = request.MobileNumber.Trim().Replace(" ", "");
        if (await db.CustomerProfiles.AnyAsync(x => x.MobileNumber == normalizedMobile))
            return Conflict(new { errorCode = "DUPLICATE_CUSTOMER" });

        await using var walletTransaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var user = new IdentityUser { UserName = request.Email.Trim().ToLowerInvariant(), Email = request.Email.Trim().ToLowerInvariant() };
        var created = await users.CreateAsync(user, request.Password);
        if (!created.Succeeded) return BadRequest(new { errorCode = "VALIDATION_FAILED", detail = created.Errors.Select(x => x.Description) });

        var customer = new CustomerProfile
        {
            Id = Guid.NewGuid(), UserId = user.Id, MobileNumber = normalizedMobile,
            WalletId = $"PW-{Random.Shared.Next(10000000, 99999999)}", FullName = request.FullName.Trim()
        };
        var wallet = new Wallet { Id = Guid.NewGuid(), CustomerId = user.Id };

        db.CustomerProfiles.Add(customer);
        db.Wallets.Add(wallet);
        var walletAccount = new LedgerAccount { Id = Guid.NewGuid(), WalletId = wallet.Id, Code = $"WALLET-{wallet.Id}", Name = "Customer wallet liability", Type = "Liability" };
        var clearingAccount = await db.LedgerAccounts.SingleOrDefaultAsync(x => x.Code == "SYSTEM-CUSTOMER-FUNDING");
        if (clearingAccount is null)
        {
            clearingAccount = new LedgerAccount { Id = Guid.NewGuid(), Code = "SYSTEM-CUSTOMER-FUNDING", Name = "Development initial funding clearing", Type = "Asset" };
            db.LedgerAccounts.Add(clearingAccount);
        }
        db.LedgerAccounts.Add(walletAccount);
        await db.SaveChangesAsync();

        var journal = new JournalEntry
        {
            Id = Guid.NewGuid(),
            ReferenceNumber = $"FND-{Guid.NewGuid():N}",
            OriginatingRequestId = $"register-{user.Id}",
            PostedAtUtc = DateTimeOffset.UtcNow
        };
        db.JournalEntries.Add(journal);
        db.JournalLines.AddRange(
            new JournalLine
            {
                Id = Guid.NewGuid(), JournalEntryId = journal.Id,
                LedgerAccountId = clearingAccount.Id,
                DebitCentavos = 100000, CreditCentavos = 0
            },
            new JournalLine
            {
                Id = Guid.NewGuid(), JournalEntryId = journal.Id,
                LedgerAccountId = walletAccount.Id,
                DebitCentavos = 0, CreditCentavos = 100000
            });
        await db.SaveChangesAsync();
        await walletTransaction.CommitAsync();

        await signIn.SignInAsync(user, isPersistent: false);
        return Ok(new ApiResult<object>(true, new { customerId = user.Id, walletId = customer.WalletId }, HttpContext.TraceIdentifier));
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var user = await users.FindByEmailAsync(email);
        if (user is null) return Unauthorized(new { errorCode = "INVALID_CREDENTIALS", title = "Login failed" });

        var result = await signIn.PasswordSignInAsync(email, request.Password, isPersistent: false, lockoutOnFailure: true);
        if (result.RequiresTwoFactor)
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                errorCode = "MFA_REQUIRED",
                title = "Authenticator verification required",
                detail = "Enter the code from your authenticator application.",
                traceId = HttpContext.TraceIdentifier
            });
        if (!result.Succeeded) return Unauthorized(new { errorCode = "INVALID_CREDENTIALS", title = "Login failed" });

        return Ok(new ApiResult<object>(true, new { authenticated = true }, HttpContext.TraceIdentifier));
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout()
    {
        await signIn.SignOutAsync();
        return Ok(new ApiResult<object>(true, new { authenticated = false }, HttpContext.TraceIdentifier));
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<IActionResult> Me()
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Unauthorized();
        var customer = await db.CustomerProfiles.SingleAsync(x => x.UserId == user.Id);
        return Ok(new ApiResult<object>(true, new
        {
            user.Id, user.Email, customer.FullName, customer.MobileNumber, customer.WalletId, customer.AccountStatus
        }, HttpContext.TraceIdentifier));
    }

    [HttpGet("mfa/status")]
    [Authorize]
    public async Task<IActionResult> MfaStatus()
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Unauthorized();
        var enabled = await users.GetTwoFactorEnabledAsync(user);
        return Ok(new ApiResult<object>(true, new { enabled }, HttpContext.TraceIdentifier));
    }

    [HttpPost("mfa/enroll")]
    [Authorize]
    public async Task<IActionResult> MfaEnroll()
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Unauthorized();
        if (await users.GetTwoFactorEnabledAsync(user))
            return Conflict(new { errorCode = "MFA_ALREADY_ENABLED", title = "Authenticator is already enabled" });

        var reset = await users.ResetAuthenticatorKeyAsync(user);
        if (!reset.Succeeded)
            return StatusCode(StatusCodes.Status500InternalServerError,
                new { errorCode = "MFA_SETUP_FAILED", title = "Could not start authenticator setup" });
        var secret = await users.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrWhiteSpace(secret))
            return StatusCode(StatusCodes.Status500InternalServerError,
                new { errorCode = "MFA_SETUP_FAILED", title = "Could not start authenticator setup" });

        var email = Uri.EscapeDataString(user.Email ?? user.UserName ?? user.Id);
        var encodedSecret = Uri.EscapeDataString(secret!);
        var otpauthUri = $"otpauth://totp/Xcash:{email}?secret={encodedSecret}&issuer=Xcash&digits=6&period=30";
        return Ok(new ApiResult<object>(true, new { secret, otpauthUri }, HttpContext.TraceIdentifier));
    }

    [HttpPost("mfa/verify")]
    [Authorize]
    public async Task<IActionResult> MfaVerify(MfaVerifyRequest request)
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Unauthorized();
        var valid = await users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, request.Code.Trim());
        if (!valid) return Unauthorized(new { errorCode = "INVALID_MFA_CODE", title = "Invalid authenticator code" });

        await users.SetTwoFactorEnabledAsync(user, true);
        await users.UpdateAsync(user);
        return Ok(new ApiResult<object>(true, new { enabled = true }, HttpContext.TraceIdentifier));
    }

    [HttpPost("mfa/login/verify")]
    [AllowAnonymous]
    public async Task<IActionResult> MfaLoginVerify(MfaVerifyRequest request)
    {
        var result = await signIn.TwoFactorAuthenticatorSignInAsync(request.Code.Trim(), false, false);
        if (!result.Succeeded) return Unauthorized(new { errorCode = "INVALID_MFA_CODE", title = "Invalid authenticator code" });
        return Ok(new ApiResult<object>(true, new { authenticated = true }, HttpContext.TraceIdentifier));
    }

    [HttpPost("mfa/disable")]
    [Authorize]
    public async Task<IActionResult> MfaDisable(MfaVerifyRequest request)
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Unauthorized();
        var valid = await users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, request.Code.Trim());
        if (!valid) return Unauthorized(new { errorCode = "INVALID_MFA_CODE", title = "Invalid authenticator code" });

        await users.SetTwoFactorEnabledAsync(user, false);
        await users.ResetAuthenticatorKeyAsync(user);
        await users.UpdateAsync(user);
        return Ok(new ApiResult<object>(true, new { enabled = false }, HttpContext.TraceIdentifier));
    }
}
