namespace PhilippineWallet.Domain;

public sealed class CustomerProfile
{
    public Guid Id { get; set; }
    public string UserId { get; set; } = default!;
    public string MobileNumber { get; set; } = default!;
    public string WalletId { get; set; } = default!;
    public string FullName { get; set; } = default!;
    public string AccountStatus { get; set; } = "Basic";
}

public sealed class Wallet
{
    public Guid Id { get; set; }
    public string CustomerId { get; set; } = default!;
    public byte[] RowVersion { get; set; } = [];
}

public sealed class LedgerAccount
{
    public Guid Id { get; set; }
    public Guid? WalletId { get; set; }
    public string Code { get; set; } = default!;
    public string Name { get; set; } = default!;
    public string Type { get; set; } = default!;
}

public sealed class JournalEntry
{
    public Guid Id { get; set; }
    public Guid? IdempotencyRecordId { get; set; }
    public string ReferenceNumber { get; set; } = default!;
    public string OriginatingRequestId { get; set; } = default!;
    public string Status { get; set; } = "Posted";
    public DateTimeOffset PostedAtUtc { get; set; }
    public ICollection<JournalLine> Lines { get; set; } = [];
}

public sealed class JournalLine
{
    public Guid Id { get; set; }
    public Guid JournalEntryId { get; set; }
    public Guid LedgerAccountId { get; set; }
    public long DebitCentavos { get; set; }
    public long CreditCentavos { get; set; }
}

public sealed class WalletTransaction
{
    public Guid Id { get; set; }
    public Guid? TransferQuoteId { get; set; }
    public string ReferenceNumber { get; set; } = default!;
    public string SenderCustomerId { get; set; } = default!;
    public string RecipientCustomerId { get; set; } = default!;
    public long AmountCentavos { get; set; }
    public long FeeCentavos { get; set; }
    public string Status { get; set; } = "Completed";
    public string Type { get; set; } = "Send Money";
    public string? Description { get; set; }
    public Guid JournalEntryId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
}

public sealed class IdempotencyRecord
{
    public Guid Id { get; set; }
    public string CustomerId { get; set; } = default!;
    public string Key { get; set; } = default!;
    public string RequestHash { get; set; } = default!;
    public string ResponseJson { get; set; } = default!;
    public string ProcessingState { get; set; } = "Completed";
    public DateTimeOffset CreatedAtUtc { get; set; }
}

public sealed class TransferQuote
{
    public Guid Id { get; set; }
    public string CustomerId { get; set; } = default!;
    public string RecipientCustomerId { get; set; } = default!;
    public long AmountCentavos { get; set; }
    public long FeeCentavos { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
}

public sealed class AuditLog
{
    public Guid Id { get; set; }
    public string ActorId { get; set; } = default!;
    public string Action { get; set; } = default!;
    public string TargetEntity { get; set; } = default!;
    public string Outcome { get; set; } = default!;
    public DateTimeOffset CreatedAtUtc { get; set; }
}

public sealed class PasskeyCredential
{
    public Guid Id { get; set; }
    public string UserId { get; set; } = default!;
    public string CredentialId { get; set; } = default!;
    public byte[] PublicKey { get; set; } = [];
    public uint SignCounter { get; set; }
    public string? Name { get; set; }
    public bool Revoked { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset? LastUsedAtUtc { get; set; }
}

public sealed class PasskeyChallenge
{
    public Guid Id { get; set; }
    public string? UserId { get; set; }
    public string Purpose { get; set; } = default!;
    public string Challenge { get; set; } = default!;
    public string OriginalOptionsJson { get; set; } = default!;
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public bool Used { get; set; }
}
