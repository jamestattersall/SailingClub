using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SailingClub.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261216223752_AddGroups : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ClubGroups",
            columns: table => new
            {
                ClubGroupId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                Name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ClubGroups", x => x.ClubGroupId);
            });

        migrationBuilder.CreateTable(
            name: "GroupMembers",
            columns: table => new
            {
                ClubGroupId = table.Column<int>(type: "int", nullable: false),
                MemberId = table.Column<int>(type: "int", nullable: false),
                Position = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GroupMembers", x => new { x.ClubGroupId, x.MemberId });
                table.ForeignKey(
                    name: "FK_GroupMembers_ClubGroups_ClubGroupId",
                    column: x => x.ClubGroupId,
                    principalTable: "ClubGroups",
                    principalColumn: "ClubGroupId",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_GroupMembers_Members_MemberId",
                    column: x => x.MemberId,
                    principalTable: "Members",
                    principalColumn: "MemberId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ClubGroups_Name",
            table: "ClubGroups",
            column: "Name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_GroupMembers_MemberId",
            table: "GroupMembers",
            column: "MemberId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "GroupMembers");

        migrationBuilder.DropTable(
            name: "ClubGroups");
    }
}
