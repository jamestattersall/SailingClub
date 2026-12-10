using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SailingClub.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261210145359_AddStorageRacks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_StorageAllocations_StorageSpaceId_SeasonId",
            table: "StorageAllocations");

        migrationBuilder.AddColumn<bool>(
            name: "IsRack",
            table: "StorageSpaces",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateIndex(
            name: "IX_StorageAllocations_StorageSpaceId_SeasonId",
            table: "StorageAllocations",
            columns: new[] { "StorageSpaceId", "SeasonId" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_StorageAllocations_StorageSpaceId_SeasonId",
            table: "StorageAllocations");

        migrationBuilder.DropColumn(
            name: "IsRack",
            table: "StorageSpaces");

        migrationBuilder.CreateIndex(
            name: "IX_StorageAllocations_StorageSpaceId_SeasonId",
            table: "StorageAllocations",
            columns: new[] { "StorageSpaceId", "SeasonId" },
            unique: true);
    }
}
