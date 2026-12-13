using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SailingClub.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261213112643_AddQualifications : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "QualificationId",
            table: "EventTypeDuties",
            type: "int",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "QualificationId",
            table: "DutySlots",
            type: "int",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "Qualifications",
            columns: table => new
            {
                QualificationId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                Name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                IsActive = table.Column<bool>(type: "bit", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Qualifications", x => x.QualificationId);
            });

        migrationBuilder.CreateTable(
            name: "MemberQualifications",
            columns: table => new
            {
                MemberId = table.Column<int>(type: "int", nullable: false),
                QualificationId = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MemberQualifications", x => new { x.MemberId, x.QualificationId });
                table.ForeignKey(
                    name: "FK_MemberQualifications_Members_MemberId",
                    column: x => x.MemberId,
                    principalTable: "Members",
                    principalColumn: "MemberId",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MemberQualifications_Qualifications_QualificationId",
                    column: x => x.QualificationId,
                    principalTable: "Qualifications",
                    principalColumn: "QualificationId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_EventTypeDuties_QualificationId",
            table: "EventTypeDuties",
            column: "QualificationId");

        migrationBuilder.CreateIndex(
            name: "IX_DutySlots_QualificationId",
            table: "DutySlots",
            column: "QualificationId");

        migrationBuilder.CreateIndex(
            name: "IX_MemberQualifications_QualificationId",
            table: "MemberQualifications",
            column: "QualificationId");

        migrationBuilder.CreateIndex(
            name: "IX_Qualifications_Name",
            table: "Qualifications",
            column: "Name",
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "FK_DutySlots_Qualifications_QualificationId",
            table: "DutySlots",
            column: "QualificationId",
            principalTable: "Qualifications",
            principalColumn: "QualificationId",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_EventTypeDuties_Qualifications_QualificationId",
            table: "EventTypeDuties",
            column: "QualificationId",
            principalTable: "Qualifications",
            principalColumn: "QualificationId",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_DutySlots_Qualifications_QualificationId",
            table: "DutySlots");

        migrationBuilder.DropForeignKey(
            name: "FK_EventTypeDuties_Qualifications_QualificationId",
            table: "EventTypeDuties");

        migrationBuilder.DropTable(
            name: "MemberQualifications");

        migrationBuilder.DropTable(
            name: "Qualifications");

        migrationBuilder.DropIndex(
            name: "IX_EventTypeDuties_QualificationId",
            table: "EventTypeDuties");

        migrationBuilder.DropIndex(
            name: "IX_DutySlots_QualificationId",
            table: "DutySlots");

        migrationBuilder.DropColumn(
            name: "QualificationId",
            table: "EventTypeDuties");

        migrationBuilder.DropColumn(
            name: "QualificationId",
            table: "DutySlots");
    }
}
