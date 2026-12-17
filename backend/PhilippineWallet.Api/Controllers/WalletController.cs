using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PhilippineWallet.Contracts;
using PhilippineWallet.Domain;
using PhilippineWallet.Domain.Financial;
using PhilippineWallet.Infrastructure;

namespace PhilippineWallet.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/wallet")]
public sealed class WalletController(UserManager<IdentityUser> users, WalletDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get()
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Unauthorized();
        var customer = await db.CustomerProfiles.SingleOrDefaultAsync(x => x.UserId == user.Id);
        if (customer is null) return StatusCode(StatusCodes.Status409Conflict, new { errorCode = "WALLET_PROFILE_MISSING", title = "Wallet profile is not initialized" });
        var wallet = await db.Wallets.SingleOrDefaultAsync(x => x.CustomerId == user.Id);
        if (wallet is null) return StatusCode(StatusCodes.Status409Conflict, new { errorCode = "WALLET_MISSING", title = "Wallet is not initialized" });
        var account = await db.LedgerAccounts.SingleOrDefaultAsync(x => x.WalletId == wallet.Id);
        if (account is null) return StatusCode(StatusCodes.Status409Conflict, new { errorCode = "LEDGER_ACCOUNT_MISSING", title = "Wallet ledger account is not initialized" });
        var posted = await db.JournalLines.Where(x => x.LedgerAccountId == account.Id).SumAsync(x => (long?)x.CreditCentavos - x.DebitCentavos) ?? 0;
        return Ok(new ApiResult<object>(true, new
        {
            walletId = customer.WalletId, status = customer.AccountStatus,
            available = Money.FromCentavos(posted).ToString(), posted = Money.FromCentavos(posted).ToString(), pending = "0.00"
        }, HttpContext.TraceIdentifier));
    }

    [HttpGet("transactions")]
    public async Task<IActionResult> Transactions()
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Unauthorized();
        var items = await db.WalletTransactions
            .AsNoTracking()
            .Where(x => x.SenderCustomerId == user.Id || x.RecipientCustomerId == user.Id)
            .OrderByDescending(x => x.CreatedAtUtc)
            .Select(x => new
            {
                x.Id,
                x.ReferenceNumber,
                type = x.SenderCustomerId == user.Id ? "Send Money" : "Received Money",
                direction = x.SenderCustomerId == user.Id ? "Sent" : "Received",
                counterpartyName = db.CustomerProfiles
                    .Where(profile => profile.UserId ==
                        (x.SenderCustomerId == user.Id ? x.RecipientCustomerId : x.SenderCustomerId))
                    .Select(profile => profile.FullName)
                    .FirstOrDefault() ?? (x.Type == "Cash In (Demo)" ? "Xcash Demo Funding" : "Unknown user"),
                x.AmountCentavos,
                x.FeeCentavos,
                x.Status,
                x.Description,
                date = x.CreatedAtUtc
            }).ToListAsync();
        return Ok(new ApiResult<object>(true, items, HttpContext.TraceIdentifier));
    }
}
