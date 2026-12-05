using PhilippineWallet.Contracts;
using PhilippineWallet.Domain;

namespace PhilippineWallet.Application;

public sealed record RecipientResolution(string RecipientId, string UserId, string DisplayName, string WalletId);
public sealed record TransferQuoteResult(Guid QuoteId, string RecipientName, string Amount, string Fee, string Total, DateTimeOffset ExpiresAt);
public sealed record TransferExecutionResult(Guid Id, string ReferenceNumber, string Status, string Amount);

public interface ITransferService
{
    Task<RecipientResolution?> ResolveRecipientAsync(string customerId, string recipient);
    Task<TransferQuoteResult?> CreateQuoteAsync(string customerId, string recipient, string amount);
    Task<TransferExecutionResult> ExecuteAsync(string customerId, string idempotencyKey, TransferRequest request);
}

public sealed class TransferServiceException(string errorCode, string title, string? detail = null) : Exception(title)
{
    public string ErrorCode { get; } = errorCode;
    public string Title { get; } = title;
    public string? Detail { get; } = detail;
}
