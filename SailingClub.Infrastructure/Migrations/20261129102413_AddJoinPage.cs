using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SailingClub.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261129102413_AddJoinPage : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "JoinPages",
            columns: table => new
            {
                JoinPageContentId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                Text = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                PictureDescription = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                PicturePublicId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                PictureFileName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                PictureContentType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                PictureSize = table.Column<long>(type: "bigint", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_JoinPages", x => x.JoinPageContentId);
            });

        migrationBuilder.CreateTable(
            name: "JoinPagePictures",
            columns: table => new
            {
                JoinPageContentId = table.Column<int>(type: "int", nullable: false),
                Data = table.Column<byte[]>(type: "varbinary(max)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_JoinPagePictures", x => x.JoinPageContentId);
                table.ForeignKey(
                    name: "FK_JoinPagePictures_JoinPages_JoinPageContentId",
                    column: x => x.JoinPageContentId,
                    principalTable: "JoinPages",
                    principalColumn: "JoinPageContentId",
                    onDelete: ReferentialAction.Cascade);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "JoinPagePictures");

        migrationBuilder.DropTable(
            name: "JoinPages");
    }
}
