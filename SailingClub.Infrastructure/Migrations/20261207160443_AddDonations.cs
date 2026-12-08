using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SailingClub.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261207160443_AddDonations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Donations",
            columns: table => new
            {
                DonationId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                MemberId = table.Column<int>(type: "int", nullable: false),
                Amount = table.Column<decimal>(type: "decimal(9,2)", precision: 9, scale: 2, nullable: false),
                MadeOn = table.Column<DateOnly>(type: "date", nullable: false),
                GiftAid = table.Column<bool>(type: "bit", nullable: false),
                GiftAidFirstName = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                GiftAidLastName = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                GiftAidHouse = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                GiftAidAddress = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                GiftAidPostcode = table.Column<string>(type: "nvarchar(12)", maxLength: 12, nullable: true),
                InvoiceLineId = table.Column<int>(type: "int", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Donations", x => x.DonationId);
                table.ForeignKey(
                    name: "FK_Donations_InvoiceLines_InvoiceLineId",
                    column: x => x.InvoiceLineId,
                    principalTable: "InvoiceLines",
                    principalColumn: "InvoiceLineId",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_Donations_Members_MemberId",
                    column: x => x.MemberId,
                    principalTable: "Members",
                    principalColumn: "MemberId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Donations_InvoiceLineId",
            table: "Donations",
            column: "InvoiceLineId");

        migrationBuilder.CreateIndex(
            name: "IX_Donations_MadeOn",
            table: "Donations",
            column: "MadeOn");

        migrationBuilder.CreateIndex(
            name: "IX_Donations_MemberId",
            table: "Donations",
            column: "MemberId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Donations");
    }
}
