using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PhilippineWallet.Application;
using PhilippineWallet.Contracts;
using PhilippineWallet.Domain;
using PhilippineWallet.Domain.Financial;

namespace PhilippineWallet.Infrastructure;

public sealed class TransferService(WalletDbContext db) : ITransferService
{
    public async Task<RecipientResolution?> ResolveRecipientAsync(string customerId, string recipient)
    {
        var value = recipient.Trim();
        var profile = await db.CustomerProfiles.AsNoTracking()
            .FirstOrDefaultAsync(x => x.MobileNumber == value || x.WalletId == value);
        if (profile is null || profile.UserId == customerId) return null;
        return new RecipientResolution(profile.Id.ToString(), profile.UserId, profile.FullName, profile.WalletId);
    }

    public async Task<TransferQuoteResult?> CreateQuoteAsync(string customerId, string recipient, string amount)
    {
        if (!Money.TryParse(amount, out var parsed))
            throw new TransferServiceException("INVALID_AMOUNT", "Enter a valid PHP amount");

        var resolution = await ResolveRecipientAsync(customerId, recipient);
        if (resolution is null) return null;

        var quote = new TransferQuote
        {
            Id = Guid.NewGuid(),
            CustomerId = customerId,
            RecipientCustomerId = resolution.UserId,
            AmountCentavos = parsed.Centavos,
            FeeCentavos = 0,
            ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(10)
        };
        db.TransferQuotes.Add(quote);
        await db.SaveChangesAsync();
        return new TransferQuoteResult(quote.Id, resolution.DisplayName, parsed.ToString(), "0.00", parsed.ToString(), quote.ExpiresAtUtc);
    }

    public async Task<TransferExecutionResult> ExecuteAsync(string customerId, string idempotencyKey, TransferRequest request)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await ExecuteOnceAsync(customerId, idempotencyKey, request);
            }
            catch (Exception exception) when (attempt < 3 &&
                (exception is ReservationConcurrencyException || IsDeadlock(exception)))
            {
                // The attempt transaction has been disposed. Start over with a clean
                // tracker so the idempotency key, quote use, and both balances are re-read.
                db.ChangeTracker.Clear();
            }
            catch (DbUpdateException exception) when (IsDuplicateIndex(exception, "IX_WalletTransactions_TransferQuoteId"))
            {
                db.ChangeTracker.Clear();
                throw new TransferServiceException("QUOTE_ALREADY_USED", "This transfer quote has already been used");
            }
        }
    }

    private async Task<TransferExecutionResult> ExecuteOnceAsync(string customerId, string idempotencyKey, TransferRequest request)
    {
        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(request)));
        var hash = Convert.ToHexString(hashBytes);

        var existing = await db.IdempotencyRecords.SingleOrDefaultAsync(x => x.CustomerId == customerId && x.Key == idempotencyKey);
        if (existing is not null)
        {
            if (existing.RequestHash != hash)
                throw new TransferServiceException("IDEMPOTENCY_PAYLOAD_MISMATCH", "This key was used with different data");
            if (existing.ProcessingState == "Processing")
                throw new TransferServiceException("TRANSFER_PROCESSING", "The transfer is still processing");

            using var existingResponse = JsonDocument.Parse(existing.ResponseJson);
            var root = existingResponse.RootElement;
            if (!TryGetPropertyIgnoreCase(root, "data", out var result))
                throw new TransferServiceException("IDEMPOTENCY_RESPONSE_INVALID", "Stored transaction response is unavailable");

            if (!TryGetPropertyIgnoreCase(result, "id", out var idElement)
                || !TryGetPropertyIgnoreCase(result, "referenceNumber", out var referenceElement)
                || !TryGetPropertyIgnoreCase(result, "status", out var statusElement)
                || !TryGetPropertyIgnoreCase(result, "amount", out var amountElement))
                throw new TransferServiceException("IDEMPOTENCY_RESPONSE_INVALID", "Stored transaction response is unavailable");

            return new TransferExecutionResult(
                idElement.GetGuid(),
                referenceElement.GetString()!,
                statusElement.GetString()!,
                amountElement.GetString()!);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);

        var idempotency = new IdempotencyRecord
        {
            Id = Guid.NewGuid(), CustomerId = customerId, Key = idempotencyKey,
            RequestHash = hash, ResponseJson = "{}", ProcessingState = "Processing",
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        db.IdempotencyRecords.Add(idempotency);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException exception)
        {
            await transaction.RollbackAsync();
            db.ChangeTracker.Clear();
            throw new ReservationConcurrencyException(exception);
        }

        if (!Guid.TryParse(request.QuoteId, out var quoteId))
            throw new TransferServiceException("INVALID_QUOTE", "Invalid quote");

        var quote = await db.TransferQuotes.SingleOrDefaultAsync(x => x.Id == quoteId && x.CustomerId == customerId);
        if (quote is null || quote.ExpiresAtUtc <= DateTimeOffset.UtcNow)
            throw new TransferServiceException("INVALID_OR_EXPIRED_QUOTE", "Quote is invalid or expired");
        // Always acquire the two wallet locks in the same order. Opposite-direction
        // transfers would otherwise lock sender first and deadlock each other.
        var lockOrder = new[] { customerId, quote.RecipientCustomerId }
            .Order(StringComparer.Ordinal)
            .ToArray();
        var firstWallet = await db.Wallets
            .FromSql($"SELECT * FROM wallet.Wallets WITH (UPDLOCK, HOLDLOCK) WHERE CustomerId = {lockOrder[0]}")
            .SingleAsync();
        var secondWallet = await db.Wallets
            .FromSql($"SELECT * FROM wallet.Wallets WITH (UPDLOCK, HOLDLOCK) WHERE CustomerId = {lockOrder[1]}")
            .SingleAsync();
        var senderWallet = firstWallet.CustomerId == customerId ? firstWallet : secondWallet;
        var recipientWallet = firstWallet.CustomerId == customerId ? secondWallet : firstWallet;

        // Check quote reuse after taking the ordered wallet locks. Under SERIALIZABLE,
        // checking first can hold quote-use range locks while waiting for wallet locks,
        // which can form a lock-order cycle with concurrent transfers.
        if (await db.WalletTransactions.AnyAsync(x => x.TransferQuoteId == quote.Id))
            throw new TransferServiceException("QUOTE_ALREADY_USED", "This transfer quote has already been used");

        var senderAccount = await db.LedgerAccounts.SingleAsync(x => x.WalletId == senderWallet.Id);
        var recipientAccount = await db.LedgerAccounts.SingleAsync(x => x.WalletId == recipientWallet.Id);

        var senderBalance = await db.JournalLines
            .Where(x => x.LedgerAccountId == senderAccount.Id)
            .SumAsync(x => (long?)x.CreditCentavos - x.DebitCentavos) ?? 0;

        if (senderBalance < quote.AmountCentavos)
            throw new TransferServiceException("INSUFFICIENT_FUNDS", "Insufficient Funds", "Your available balance is insufficient.");

        var reference = $"XCS-{DateTimeOffset.UtcNow:yyyyMMdd}-{Guid.NewGuid():N}"[..31].ToUpperInvariant();
        var journal = new JournalEntry
        {
            Id = Guid.NewGuid(), IdempotencyRecordId = idempotency.Id, ReferenceNumber = reference,
            OriginatingRequestId = idempotencyKey, PostedAtUtc = DateTimeOffset.UtcNow
        };
        db.JournalEntries.Add(journal);
        db.JournalLines.AddRange(
            new JournalLine { Id = Guid.NewGuid(), JournalEntryId = journal.Id, LedgerAccountId = senderAccount.Id, DebitCentavos = quote.AmountCentavos, CreditCentavos = 0 },
            new JournalLine { Id = Guid.NewGuid(), JournalEntryId = journal.Id, LedgerAccountId = recipientAccount.Id, DebitCentavos = 0, CreditCentavos = quote.AmountCentavos });

        var walletTransaction = new WalletTransaction
        {
            Id = Guid.NewGuid(), TransferQuoteId = quote.Id, ReferenceNumber = reference, SenderCustomerId = customerId,
            RecipientCustomerId = quote.RecipientCustomerId, AmountCentavos = quote.AmountCentavos,
            FeeCentavos = quote.FeeCentavos, Status = "Completed", Type = "Send Money",
            Description = request.Description, JournalEntryId = journal.Id,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        db.WalletTransactions.Add(walletTransaction);

        var responseData = new { id = walletTransaction.Id, referenceNumber = reference, status = "Completed", amount = Money.FromCentavos(quote.AmountCentavos).ToString() };
        idempotency.ResponseJson = JsonSerializer.Serialize(new ApiResult<object>(true, responseData));
        idempotency.ProcessingState = "Completed";
        db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(), ActorId = customerId, Action = "TransferCompleted",
            TargetEntity = reference, Outcome = "Success", CreatedAtUtc = DateTimeOffset.UtcNow
        });

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new TransferExecutionResult(walletTransaction.Id, reference, "Completed", responseData.amount);
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement element, string name, out JsonElement value)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private static bool IsDeadlock(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException!)
            if (current is Microsoft.Data.SqlClient.SqlException sql && sql.Number == 1205)
                return true;
        return false;
    }

    private static bool IsDuplicateIndex(DbUpdateException exception, string indexName)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
            if (current is Microsoft.Data.SqlClient.SqlException sql
                && sql.Errors.Cast<Microsoft.Data.SqlClient.SqlError>().Any(error => error.Number is 2601 or 2627)
                && sql.Message.Contains(indexName, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    private sealed class ReservationConcurrencyException(Exception innerException)
        : Exception("The idempotency reservation encountered a concurrency conflict.", innerException);
}
