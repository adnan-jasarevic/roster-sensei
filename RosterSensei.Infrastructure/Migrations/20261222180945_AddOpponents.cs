using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace RosterSensei.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddOpponents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "OpponentId",
                table: "Matches",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Opponents",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TeamId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Opponents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Opponents_Teams_TeamId",
                        column: x => x.TeamId,
                        principalTable: "Teams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "OpponentNames",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OpponentId = table.Column<int>(type: "integer", nullable: false),
                    TeamId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OpponentNames", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OpponentNames_Opponents_OpponentId",
                        column: x => x.OpponentId,
                        principalTable: "Opponents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Matches_OpponentId",
                table: "Matches",
                column: "OpponentId");

            migrationBuilder.CreateIndex(
                name: "IX_OpponentNames_OpponentId",
                table: "OpponentNames",
                column: "OpponentId");

            migrationBuilder.CreateIndex(
                name: "IX_OpponentNames_TeamId_Key",
                table: "OpponentNames",
                columns: new[] { "TeamId", "Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Opponents_TeamId",
                table: "Opponents",
                column: "TeamId");

            migrationBuilder.AddForeignKey(
                name: "FK_Matches_Opponents_OpponentId",
                table: "Matches",
                column: "OpponentId",
                principalTable: "Opponents",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            // Existing matches: one opponent per name, ignoring case and spaces like OpponentName.KeyOf, spelled
            // the way most of its matches spell it. Placeholders such as "TBD" stay without an opponent.
            // The ICU collation lowercases letters like "Š" whatever locale the database has.
            migrationBuilder.Sql("""
                CREATE TEMPORARY TABLE match_opponents ON COMMIT DROP AS
                SELECT m."Id" AS match_id, m."TeamId" AS team_id, left(btrim(m."OpponentName"), 100) AS name,
                       left(lower(regexp_replace(m."OpponentName", '\s+', '', 'g') COLLATE "und-x-icu"), 100) AS key
                FROM "Matches" m
                WHERE m."TeamId" IS NOT NULL;

                DELETE FROM match_opponents WHERE key IN ('', 'tbd', 'tba', 'unknown', 'unknownopponent');

                CREATE TEMPORARY TABLE new_opponents ON COMMIT DROP AS
                SELECT DISTINCT ON (team_id, key)
                       nextval(pg_get_serial_sequence('"Opponents"', 'Id'))::integer AS id, team_id, key, name
                FROM (SELECT team_id, key, name, count(*) AS uses, max(match_id) AS latest
                      FROM match_opponents GROUP BY team_id, key, name) spellings
                ORDER BY team_id, key, uses DESC, latest DESC;

                INSERT INTO "Opponents" ("Id", "TeamId", "Name", "Version") SELECT id, team_id, name, 0 FROM new_opponents;
                INSERT INTO "OpponentNames" ("OpponentId", "TeamId", "Name", "Key") SELECT id, team_id, name, key FROM new_opponents;

                UPDATE "Matches" m SET "OpponentId" = o.id, "OpponentName" = o.name
                FROM match_opponents mo JOIN new_opponents o ON o.team_id = mo.team_id AND o.key = mo.key
                WHERE m."Id" = mo.match_id;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Matches_Opponents_OpponentId",
                table: "Matches");

            migrationBuilder.DropTable(
                name: "OpponentNames");

            migrationBuilder.DropTable(
                name: "Opponents");

            migrationBuilder.DropIndex(
                name: "IX_Matches_OpponentId",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "OpponentId",
                table: "Matches");
        }
    }
}
