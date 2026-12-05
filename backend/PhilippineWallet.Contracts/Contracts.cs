namespace PhilippineWallet.Contracts;

public sealed record RegisterRequest(string FullName, string MobileNumber, string Email, string Password);
public sealed record LoginRequest(string Email, string Password);
public sealed record TransferQuoteRequest(string Recipient, string Amount);
public sealed record TransferRequest(string QuoteId, string? Description);
public sealed record ResolveRecipientRequest(string Recipient);
public sealed record ApiResult<T>(bool Success, T? Data, string? RequestId = null);
