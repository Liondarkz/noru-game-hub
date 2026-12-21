using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Noru.Database.Migrations
{
    /// <inheritdoc />
    public partial class Metadata : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "MetadataFetchedAt",
                table: "Games",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MetadataStatus",
                table: "Games",
                type: "TEXT",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SteamAppId",
                table: "Games",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Games_MetadataFetchedAt",
                table: "Games",
                column: "MetadataFetchedAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Games_MetadataFetchedAt",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "MetadataFetchedAt",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "MetadataStatus",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "SteamAppId",
                table: "Games");
        }
    }
}
