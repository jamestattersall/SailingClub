using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SailingClub.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261130180743_AddBoatParkRequests : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "DeclineReason",
            table: "Boats",
            type: "nvarchar(300)",
            maxLength: 300,
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "RemovedOn",
            table: "Boats",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "RequestedOn",
            table: "Boats",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<byte>(
            name: "Status",
            table: "Boats",
            type: "tinyint",
            nullable: false,
            defaultValue: (byte)1);

        migrationBuilder.CreateIndex(
            name: "IX_Boats_Status",
            table: "Boats",
            column: "Status");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Boats_Status",
            table: "Boats");

        migrationBuilder.DropColumn(
            name: "DeclineReason",
            table: "Boats");

        migrationBuilder.DropColumn(
            name: "RemovedOn",
            table: "Boats");

        migrationBuilder.DropColumn(
            name: "RequestedOn",
            table: "Boats");

        migrationBuilder.DropColumn(
            name: "Status",
            table: "Boats");
    }
}
