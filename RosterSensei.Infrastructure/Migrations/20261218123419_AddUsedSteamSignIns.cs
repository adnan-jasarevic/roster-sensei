using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RosterSensei.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddUsedSteamSignIns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The old SteamSignInStates table is no longer used, but stays for now: the previous version still needs
            // it while a deploy is running and after a rollback. A later migration can drop it.
            migrationBuilder.CreateTable(
                name: "UsedSteamSignIns",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(32)", unicode: false, maxLength: 32, nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UsedSteamSignIns", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_UsedSteamSignIns_ExpiresAt",
                table: "UsedSteamSignIns",
                column: "ExpiresAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "UsedSteamSignIns");
        }
    }
}
