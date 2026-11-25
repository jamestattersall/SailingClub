using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SailingClub.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261124212310_AddGoCardlessPayments : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "ExternalId",
            table: "Payments",
            type: "nvarchar(50)",
            maxLength: 50,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "GoCardlessPayments",
            columns: table => new
            {
                GoCardlessPaymentId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                InvoiceId = table.Column<int>(type: "int", nullable: false),
                Amount = table.Column<decimal>(type: "decimal(9,2)", precision: 9, scale: 2, nullable: false),
                Status = table.Column<byte>(type: "tinyint", nullable: false),
                BillingRequestId = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                PaymentId = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GoCardlessPayments", x => x.GoCardlessPaymentId);
                table.ForeignKey(
                    name: "FK_GoCardlessPayments_Invoices_InvoiceId",
                    column: x => x.InvoiceId,
                    principalTable: "Invoices",
                    principalColumn: "InvoiceId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "ProcessedWebhookEvents",
            columns: table => new
            {
                EventId = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                ResourceType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                Action = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                ProcessedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ProcessedWebhookEvents", x => x.EventId);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Payments_ExternalId",
            table: "Payments",
            column: "ExternalId",
            unique: true,
            filter: "[ExternalId] IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_GoCardlessPayments_BillingRequestId",
            table: "GoCardlessPayments",
            column: "BillingRequestId",
            unique: true,
            filter: "[BillingRequestId] IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_GoCardlessPayments_InvoiceId_Status",
            table: "GoCardlessPayments",
            columns: new[] { "InvoiceId", "Status" });

        migrationBuilder.CreateIndex(
            name: "IX_GoCardlessPayments_PaymentId",
            table: "GoCardlessPayments",
            column: "PaymentId",
            unique: true,
            filter: "[PaymentId] IS NOT NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "GoCardlessPayments");

        migrationBuilder.DropTable(
            name: "ProcessedWebhookEvents");

        migrationBuilder.DropIndex(
            name: "IX_Payments_ExternalId",
            table: "Payments");

        migrationBuilder.DropColumn(
            name: "ExternalId",
            table: "Payments");
    }
}
