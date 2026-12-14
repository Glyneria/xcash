using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using PhilippineWallet.Domain;

namespace PhilippineWallet.Infrastructure;

public sealed class WalletDbContext(DbContextOptions<WalletDbContext> options) : IdentityDbContext(options)
{
    public DbSet<CustomerProfile> CustomerProfiles => Set<CustomerProfile>();
    public DbSet<Wallet> Wallets => Set<Wallet>();
    public DbSet<LedgerAccount> LedgerAccounts => Set<LedgerAccount>();
    public DbSet<JournalEntry> JournalEntries => Set<JournalEntry>();
    public DbSet<JournalLine> JournalLines => Set<JournalLine>();
    public DbSet<WalletTransaction> WalletTransactions => Set<WalletTransaction>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();
    public DbSet<TransferQuote> TransferQuotes => Set<TransferQuote>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<PasskeyCredential> PasskeyCredentials => Set<PasskeyCredential>();
    public DbSet<PasskeyChallenge> PasskeyChallenges => Set<PasskeyChallenge>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<Microsoft.AspNetCore.Identity.IdentityRole>().ToTable("Roles", "auth");
        b.Entity<Microsoft.AspNetCore.Identity.IdentityRoleClaim<string>>().ToTable("RoleClaims", "auth");
        b.Entity<Microsoft.AspNetCore.Identity.IdentityUser>().ToTable("Users", "auth");
        b.Entity<Microsoft.AspNetCore.Identity.IdentityUserClaim<string>>().ToTable("UserClaims", "auth");
        b.Entity<Microsoft.AspNetCore.Identity.IdentityUserLogin<string>>().ToTable("UserLogins", "auth");
        b.Entity<Microsoft.AspNetCore.Identity.IdentityUserRole<string>>().ToTable("UserRoles", "auth");
        b.Entity<Microsoft.AspNetCore.Identity.IdentityUserToken<string>>().ToTable("UserTokens", "auth");

        b.Entity<CustomerProfile>(e =>
        {
            e.ToTable("CustomerProfiles", "wallet");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.MobileNumber).IsUnique();
            e.HasIndex(x => x.WalletId).IsUnique();
        });
        b.Entity<Wallet>(e =>
        {
            e.ToTable("Wallets", "wallet");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.CustomerId).IsUnique();
            e.Property(x => x.RowVersion).IsRowVersion();
        });
        b.Entity<LedgerAccount>(e =>
        {
            e.ToTable("LedgerAccounts", "wallet");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Code).IsUnique();
        });
        b.Entity<JournalEntry>(e =>
        {
            e.ToTable("JournalEntries", "wallet");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.ReferenceNumber).IsUnique();
            e.HasIndex(x => x.OriginatingRequestId);
            e.HasIndex(x => x.IdempotencyRecordId).IsUnique()
                .HasFilter("[IdempotencyRecordId] IS NOT NULL");
            e.HasOne<IdempotencyRecord>().WithMany().HasForeignKey(x => x.IdempotencyRecordId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<JournalLine>(e =>
        {
            e.ToTable("JournalLines", "wallet");
            e.HasKey(x => x.Id);
            e.Property(x => x.DebitCentavos).HasColumnType("bigint");
            e.Property(x => x.CreditCentavos).HasColumnType("bigint");
            e.HasIndex(x => x.JournalEntryId);
        });
        b.Entity<WalletTransaction>(e =>
        {
            e.ToTable("WalletTransactions", "wallet");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.ReferenceNumber).IsUnique();
            e.HasIndex(x => x.TransferQuoteId).IsUnique()
                .HasFilter("[TransferQuoteId] IS NOT NULL");
            e.HasIndex(x => x.SenderCustomerId);
            e.HasIndex(x => x.RecipientCustomerId);
        });
        b.Entity<IdempotencyRecord>(e =>
        {
            e.ToTable("IdempotencyRecords", "wallet");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.CustomerId, x.Key }).IsUnique();
        });
        b.Entity<TransferQuote>(e =>
        {
            e.ToTable("TransferQuotes", "wallet");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.CustomerId);
        });
        b.Entity<AuditLog>(e =>
        {
            e.ToTable("AuditLogs", "audit");
            e.HasKey(x => x.Id);
        });
        b.Entity<PasskeyCredential>(e =>
        {
            e.ToTable("PasskeyCredentials", "auth");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.CredentialId).IsUnique();
            e.HasIndex(x => x.UserId);
        });
        b.Entity<PasskeyChallenge>(e =>
        {
            e.ToTable("PasskeyChallenges", "auth");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Challenge);
            e.HasIndex(x => x.UserId);
        });
    }
}
