using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RosterSensei.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddStratAssignments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "StratAssignments",
                columns: table => new
                {
                    TeamId = table.Column<int>(type: "integer", nullable: false),
                    Slot = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StratAssignments", x => new { x.TeamId, x.Slot });
                    table.ForeignKey(
                        name: "FK_StratAssignments_TeamMembers_UserId_TeamId",
                        columns: x => new { x.UserId, x.TeamId },
                        principalTable: "TeamMembers",
                        principalColumns: new[] { "UserId", "TeamId" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StratAssignments_UserId_TeamId",
                table: "StratAssignments",
                columns: new[] { "UserId", "TeamId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "StratAssignments");
        }
    }
}
