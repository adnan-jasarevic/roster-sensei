using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace RosterSensei.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDemoRoundLog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "FirstDeaths",
                table: "DemoPlayerStats",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OpeningKills",
                table: "DemoPlayerStats",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DemoRounds",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    MatchDemoImportId = table.Column<int>(type: "integer", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    OurSideCt = table.Column<bool>(type: "boolean", nullable: false),
                    Won = table.Column<bool>(type: "boolean", nullable: false),
                    Opening = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DemoRounds", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DemoRounds_MatchDemoImports_MatchDemoImportId",
                        column: x => x.MatchDemoImportId,
                        principalTable: "MatchDemoImports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DemoRounds_MatchDemoImportId_Number",
                table: "DemoRounds",
                columns: new[] { "MatchDemoImportId", "Number" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DemoRounds");

            migrationBuilder.DropColumn(
                name: "FirstDeaths",
                table: "DemoPlayerStats");

            migrationBuilder.DropColumn(
                name: "OpeningKills",
                table: "DemoPlayerStats");
        }
    }
}
