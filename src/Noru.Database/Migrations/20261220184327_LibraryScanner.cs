using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Noru.Database.Migrations
{
    /// <inheritdoc />
    public partial class LibraryScanner : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Notes",
                table: "ScanRuns",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "GameId",
                table: "ScanRunItems",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PlatformKey",
                table: "ScanRunItems",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Title",
                table: "ScanRunItems",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "NeedsConfirmation",
                table: "Games",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "NormalizedTitle",
                table: "Games",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "SourcePath",
                table: "GameInstallations",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "UserEdited",
                table: "GameInstallations",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "IgnoredInstallations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    PlatformId = table.Column<int>(type: "INTEGER", nullable: false),
                    ExternalId = table.Column<string>(type: "TEXT", maxLength: 512, nullable: false),
                    Title = table.Column<string>(type: "TEXT", nullable: true),
                    IgnoredAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IgnoredInstallations", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Games_NeedsConfirmation",
                table: "Games",
                column: "NeedsConfirmation");

            migrationBuilder.CreateIndex(
                name: "IX_Games_NormalizedTitle",
                table: "Games",
                column: "NormalizedTitle");

            migrationBuilder.CreateIndex(
                name: "IX_IgnoredInstallations_PlatformId_ExternalId",
                table: "IgnoredInstallations",
                columns: new[] { "PlatformId", "ExternalId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IgnoredInstallations");

            migrationBuilder.DropIndex(
                name: "IX_Games_NeedsConfirmation",
                table: "Games");

            migrationBuilder.DropIndex(
                name: "IX_Games_NormalizedTitle",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "Notes",
                table: "ScanRuns");

            migrationBuilder.DropColumn(
                name: "GameId",
                table: "ScanRunItems");

            migrationBuilder.DropColumn(
                name: "PlatformKey",
                table: "ScanRunItems");

            migrationBuilder.DropColumn(
                name: "Title",
                table: "ScanRunItems");

            migrationBuilder.DropColumn(
                name: "NeedsConfirmation",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "NormalizedTitle",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "SourcePath",
                table: "GameInstallations");

            migrationBuilder.DropColumn(
                name: "UserEdited",
                table: "GameInstallations");
        }
    }
}
