using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SailingClub.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261128164030_AddCarouselImages : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CarouselImages",
            columns: table => new
            {
                CarouselImageId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                PublicId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Description = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                FileName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                ContentType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                Size = table.Column<long>(type: "bigint", nullable: false),
                SortOrder = table.Column<int>(type: "int", nullable: false),
                IsVisible = table.Column<bool>(type: "bit", nullable: false),
                UploadedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CarouselImages", x => x.CarouselImageId);
            });

        migrationBuilder.CreateTable(
            name: "CarouselImageFiles",
            columns: table => new
            {
                CarouselImageId = table.Column<int>(type: "int", nullable: false),
                Data = table.Column<byte[]>(type: "varbinary(max)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CarouselImageFiles", x => x.CarouselImageId);
                table.ForeignKey(
                    name: "FK_CarouselImageFiles_CarouselImages_CarouselImageId",
                    column: x => x.CarouselImageId,
                    principalTable: "CarouselImages",
                    principalColumn: "CarouselImageId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CarouselImages_PublicId",
            table: "CarouselImages",
            column: "PublicId",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CarouselImageFiles");

        migrationBuilder.DropTable(
            name: "CarouselImages");
    }
}
