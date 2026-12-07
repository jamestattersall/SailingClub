using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SailingClub.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261204220222_AddClubKeys : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ClubSettings",
            columns: table => new
            {
                ClubSettingsId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                KeyDeposit = table.Column<decimal>(type: "decimal(9,2)", precision: 9, scale: 2, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ClubSettings", x => x.ClubSettingsId);
            });

        migrationBuilder.CreateTable(
            name: "KeyRequests",
            columns: table => new
            {
                KeyRequestId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                MemberId = table.Column<int>(type: "int", nullable: false),
                Deposit = table.Column<decimal>(type: "decimal(9,2)", precision: 9, scale: 2, nullable: false),
                Status = table.Column<byte>(type: "tinyint", nullable: false),
                OrderedOn = table.Column<DateOnly>(type: "date", nullable: false),
                InvoiceLineId = table.Column<int>(type: "int", nullable: true),
                KeyNumber = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                HandedOverOn = table.Column<DateOnly>(type: "date", nullable: true),
                ReturnedOn = table.Column<DateOnly>(type: "date", nullable: true),
                RefundedOn = table.Column<DateOnly>(type: "date", nullable: true),
                RefundMethod = table.Column<byte>(type: "tinyint", nullable: true),
                RefundReference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                GoCardlessRefundId = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                RefundAttempts = table.Column<int>(type: "int", nullable: false),
                Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_KeyRequests", x => x.KeyRequestId);
                table.ForeignKey(
                    name: "FK_KeyRequests_InvoiceLines_InvoiceLineId",
                    column: x => x.InvoiceLineId,
                    principalTable: "InvoiceLines",
                    principalColumn: "InvoiceLineId",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_KeyRequests_Members_MemberId",
                    column: x => x.MemberId,
                    principalTable: "Members",
                    principalColumn: "MemberId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_KeyRequests_GoCardlessRefundId",
            table: "KeyRequests",
            column: "GoCardlessRefundId",
            unique: true,
            filter: "[GoCardlessRefundId] IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_KeyRequests_InvoiceLineId",
            table: "KeyRequests",
            column: "InvoiceLineId");

        migrationBuilder.CreateIndex(
            name: "IX_KeyRequests_MemberId",
            table: "KeyRequests",
            column: "MemberId");

        migrationBuilder.CreateIndex(
            name: "IX_KeyRequests_Status",
            table: "KeyRequests",
            column: "Status");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ClubSettings");

        migrationBuilder.DropTable(
            name: "KeyRequests");
    }
}
