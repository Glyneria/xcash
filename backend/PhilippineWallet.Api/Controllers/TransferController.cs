using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PhilippineWallet.Application;
using PhilippineWallet.Contracts;
using PhilippineWallet.Domain.Financial;
using PhilippineWallet.Domain;
using PhilippineWallet.Infrastructure;

namespace PhilippineWallet.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1")]
public sealed class TransferController(UserManager<IdentityUser> users, ITransferService transfers) : ControllerBase
{
    [HttpPost("recipients/resolve")]
    public async Task<IActionResult> Resolve(ResolveRecipientRequest request)
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Unauthorized();
        var recipient = await transfers.ResolveRecipientAsync(user.Id, request.Recipient);
        if (recipient is null)
            return NotFound(new { errorCode = "RECIPIENT_NOT_FOUND", title = "Recipient not found" });

        return Ok(new ApiResult<object>(true, new
        {
            recipientId = recipient.RecipientId,
            recipient.UserId,
            displayName = recipient.DisplayName,
            recipient.WalletId
        }, HttpContext.TraceIdentifier));
    }

    [HttpPost("transfers/quotes")]
    public async Task<IActionResult> Quote(TransferQuoteRequest request)
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Unauthorized();

        try
        {
            var quote = await transfers.CreateQuoteAsync(user.Id, request.Recipient, request.Amount);
            if (quote is null)
                return NotFound(new { errorCode = "RECIPIENT_NOT_FOUND", title = "Recipient not found" });

            return Ok(new ApiResult<object>(true, new
            {
                quoteId = quote.QuoteId,
                recipientName = quote.RecipientName,
                amount = quote.Amount,
                fee = quote.Fee,
                total = quote.Total,
                expiresAt = quote.ExpiresAt
            }, HttpContext.TraceIdentifier));
        }
        catch (TransferServiceException exception)
        {
            return BadRequest(new
            {
                errorCode = exception.ErrorCode,
                title = exception.Title,
                detail = exception.Detail
            });
        }
    }

    [HttpPost("transfers")]
    public async Task<IActionResult> Execute([FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, TransferRequest request)
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Unauthorized();
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            return BadRequest(new { errorCode = "IDEMPOTENCY_KEY_REQUIRED", title = "Idempotency key required" });

        try
        {
            var result = await transfers.ExecuteAsync(user.Id, idempotencyKey, request);
            return Ok(new ApiResult<object>(true, new
            {
                id = result.Id,
                referenceNumber = result.ReferenceNumber,
                status = result.Status,
                amount = result.Amount
            }, HttpContext.TraceIdentifier));
        }
        catch (TransferServiceException exception)
        {
            var status = exception.ErrorCode is "INSUFFICIENT_FUNDS" or "INVALID_OR_EXPIRED_QUOTE" or "INVALID_QUOTE"
                ? StatusCodes.Status400BadRequest
                : StatusCodes.Status409Conflict;
            return StatusCode(status, new
            {
                errorCode = exception.ErrorCode,
                title = exception.Title,
                detail = exception.Detail
            });
        }
        catch (DbUpdateException exception) when (exception.InnerException?.Message.Contains("IX_IdempotencyRecords_CustomerId_Key", StringComparison.OrdinalIgnoreCase) == true)
        {
            return Conflict(new { errorCode = "IDEMPOTENT_REQUEST_RETRY", title = "The request is already being processed or was completed" });
        }
    }
}
