using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SailingClub.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261208100638_AddArticles : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "ArticleId",
            table: "SiteMenuItems",
            type: "int",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "Articles",
            columns: table => new
            {
                ArticleId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                Title = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                Layout = table.Column<byte>(type: "tinyint", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Articles", x => x.ArticleId);
            });

        migrationBuilder.CreateTable(
            name: "ArticleSections",
            columns: table => new
            {
                ArticleSectionId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                ArticleId = table.Column<int>(type: "int", nullable: false),
                SortOrder = table.Column<int>(type: "int", nullable: false),
                Subtitle = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                Body = table.Column<string>(type: "nvarchar(max)", maxLength: 20000, nullable: false),
                PictureDescription = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                PicturePublicId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                PictureFileName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                PictureContentType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                PictureSize = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ArticleSections", x => x.ArticleSectionId);
                table.ForeignKey(
                    name: "FK_ArticleSections_Articles_ArticleId",
                    column: x => x.ArticleId,
                    principalTable: "Articles",
                    principalColumn: "ArticleId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ArticleSectionPictures",
            columns: table => new
            {
                ArticleSectionId = table.Column<int>(type: "int", nullable: false),
                Data = table.Column<byte[]>(type: "varbinary(max)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ArticleSectionPictures", x => x.ArticleSectionId);
                table.ForeignKey(
                    name: "FK_ArticleSectionPictures_ArticleSections_ArticleSectionId",
                    column: x => x.ArticleSectionId,
                    principalTable: "ArticleSections",
                    principalColumn: "ArticleSectionId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_SiteMenuItems_ArticleId",
            table: "SiteMenuItems",
            column: "ArticleId");

        migrationBuilder.CreateIndex(
            name: "IX_ArticleSections_ArticleId_SortOrder",
            table: "ArticleSections",
            columns: new[] { "ArticleId", "SortOrder" });

        migrationBuilder.CreateIndex(
            name: "IX_ArticleSections_PicturePublicId",
            table: "ArticleSections",
            column: "PicturePublicId",
            unique: true,
            filter: "[PicturePublicId] IS NOT NULL");

        migrationBuilder.AddForeignKey(
            name: "FK_SiteMenuItems_Articles_ArticleId",
            table: "SiteMenuItems",
            column: "ArticleId",
            principalTable: "Articles",
            principalColumn: "ArticleId",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_SiteMenuItems_Articles_ArticleId",
            table: "SiteMenuItems");

        migrationBuilder.DropTable(
            name: "ArticleSectionPictures");

        migrationBuilder.DropTable(
            name: "ArticleSections");

        migrationBuilder.DropTable(
            name: "Articles");

        migrationBuilder.DropIndex(
            name: "IX_SiteMenuItems_ArticleId",
            table: "SiteMenuItems");

        migrationBuilder.DropColumn(
            name: "ArticleId",
            table: "SiteMenuItems");
    }
}
