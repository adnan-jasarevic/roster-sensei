using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RosterSensei.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RemoveDemoParserStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DemoParserStatuses");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DemoParserStatuses",
                columns: table => new
                {
                    ParserVersion = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    PausedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PausedForPatch = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DemoParserStatuses", x => x.ParserVersion);
                });
        }
    }
}
