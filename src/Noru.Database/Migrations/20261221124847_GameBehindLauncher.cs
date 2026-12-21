using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Noru.Database.Migrations
{
    /// <inheritdoc />
    public partial class GameBehindLauncher : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "GameExecutablePath",
                table: "GameInstallations",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GameExecutablePath",
                table: "GameInstallations");
        }
    }
}
