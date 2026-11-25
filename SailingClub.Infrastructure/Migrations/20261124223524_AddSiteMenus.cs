using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SailingClub.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261124223524_AddSiteMenus : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "SiteDocuments",
            columns: table => new
            {
                SiteDocumentId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                PublicId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Title = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                FileName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                ContentType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                Size = table.Column<long>(type: "bigint", nullable: false),
                UploadedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SiteDocuments", x => x.SiteDocumentId);
            });

        migrationBuilder.CreateTable(
            name: "SiteDocumentFiles",
            columns: table => new
            {
                SiteDocumentId = table.Column<int>(type: "int", nullable: false),
                Data = table.Column<byte[]>(type: "varbinary(max)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SiteDocumentFiles", x => x.SiteDocumentId);
                table.ForeignKey(
                    name: "FK_SiteDocumentFiles_SiteDocuments_SiteDocumentId",
                    column: x => x.SiteDocumentId,
                    principalTable: "SiteDocuments",
                    principalColumn: "SiteDocumentId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "SiteMenuItems",
            columns: table => new
            {
                SiteMenuItemId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                ParentId = table.Column<int>(type: "int", nullable: true),
                Label = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                SortOrder = table.Column<int>(type: "int", nullable: false),
                Placement = table.Column<byte>(type: "tinyint", nullable: false),
                IsVisible = table.Column<bool>(type: "bit", nullable: false),
                Kind = table.Column<byte>(type: "tinyint", nullable: false),
                Url = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                SiteDocumentId = table.Column<int>(type: "int", nullable: true),
                Content = table.Column<string>(type: "nvarchar(max)", nullable: true),
                ShowOnHomePage = table.Column<bool>(type: "bit", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SiteMenuItems", x => x.SiteMenuItemId);
                table.ForeignKey(
                    name: "FK_SiteMenuItems_SiteDocuments_SiteDocumentId",
                    column: x => x.SiteDocumentId,
                    principalTable: "SiteDocuments",
                    principalColumn: "SiteDocumentId",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_SiteMenuItems_SiteMenuItems_ParentId",
                    column: x => x.ParentId,
                    principalTable: "SiteMenuItems",
                    principalColumn: "SiteMenuItemId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_SiteDocuments_PublicId",
            table: "SiteDocuments",
            column: "PublicId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_SiteMenuItems_ParentId_SortOrder",
            table: "SiteMenuItems",
            columns: new[] { "ParentId", "SortOrder" });

        migrationBuilder.CreateIndex(
            name: "IX_SiteMenuItems_SiteDocumentId",
            table: "SiteMenuItems",
            column: "SiteDocumentId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "SiteDocumentFiles");

        migrationBuilder.DropTable(
            name: "SiteMenuItems");

        migrationBuilder.DropTable(
            name: "SiteDocuments");
    }
}
