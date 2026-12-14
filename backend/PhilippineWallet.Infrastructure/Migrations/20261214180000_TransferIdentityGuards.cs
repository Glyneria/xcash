using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PhilippineWallet.Infrastructure.Migrations;

[DbContext(typeof(WalletDbContext))]
[Migration("20261214180000_TransferIdentityGuards")]
public sealed class TransferIdentityGuards : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_JournalEntries_OriginatingRequestId",
            schema: "wallet",
            table: "JournalEntries");

        migrationBuilder.AddColumn<Guid>(
            name: "IdempotencyRecordId",
            schema: "wallet",
            table: "JournalEntries",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "TransferQuoteId",
            schema: "wallet",
            table: "WalletTransactions",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_JournalEntries_OriginatingRequestId",
            schema: "wallet",
            table: "JournalEntries",
            column: "OriginatingRequestId");

        migrationBuilder.CreateIndex(
            name: "IX_JournalEntries_IdempotencyRecordId",
            schema: "wallet",
            table: "JournalEntries",
            column: "IdempotencyRecordId",
            unique: true,
            filter: "[IdempotencyRecordId] IS NOT NULL");

        migrationBuilder.AddForeignKey(
            name: "FK_JournalEntries_IdempotencyRecords_IdempotencyRecordId",
            schema: "wallet",
            table: "JournalEntries",
            column: "IdempotencyRecordId",
            principalSchema: "wallet",
            principalTable: "IdempotencyRecords",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.CreateIndex(
            name: "IX_WalletTransactions_TransferQuoteId",
            schema: "wallet",
            table: "WalletTransactions",
            column: "TransferQuoteId",
            unique: true,
            filter: "[TransferQuoteId] IS NOT NULL");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_JournalEntries_IdempotencyRecords_IdempotencyRecordId",
            schema: "wallet",
            table: "JournalEntries");

        migrationBuilder.DropIndex(
            name: "IX_JournalEntries_OriginatingRequestId",
            schema: "wallet",
            table: "JournalEntries");
        migrationBuilder.DropIndex(
            name: "IX_JournalEntries_IdempotencyRecordId",
            schema: "wallet",
            table: "JournalEntries");
        migrationBuilder.DropIndex(
            name: "IX_WalletTransactions_TransferQuoteId",
            schema: "wallet",
            table: "WalletTransactions");

        migrationBuilder.DropColumn(name: "IdempotencyRecordId", schema: "wallet", table: "JournalEntries");
        migrationBuilder.DropColumn(name: "TransferQuoteId", schema: "wallet", table: "WalletTransactions");

        migrationBuilder.CreateIndex(
            name: "IX_JournalEntries_OriginatingRequestId",
            schema: "wallet",
            table: "JournalEntries",
            column: "OriginatingRequestId",
            unique: true);
    }
}
