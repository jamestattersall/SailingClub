using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SailingClub.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20270101233439_AddDutySwaps : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "DutySwapOffers",
            columns: table => new
            {
                DutySlotId = table.Column<int>(type: "int", nullable: false),
                MemberId = table.Column<int>(type: "int", nullable: false),
                OfferedByMemberId = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DutySwapOffers", x => new { x.DutySlotId, x.MemberId, x.OfferedByMemberId });
                table.ForeignKey(
                    name: "FK_DutySwapOffers_DutyAssignments_DutySlotId_MemberId",
                    columns: x => new { x.DutySlotId, x.MemberId },
                    principalTable: "DutyAssignments",
                    principalColumns: new[] { "DutySlotId", "MemberId" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_DutySwapOffers_Members_OfferedByMemberId",
                    column: x => x.OfferedByMemberId,
                    principalTable: "Members",
                    principalColumn: "MemberId");
            });

        migrationBuilder.CreateIndex(
            name: "IX_DutySwapOffers_OfferedByMemberId",
            table: "DutySwapOffers",
            column: "OfferedByMemberId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "DutySwapOffers");
    }
}
