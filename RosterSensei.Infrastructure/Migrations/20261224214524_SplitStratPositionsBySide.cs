using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RosterSensei.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SplitStratPositionsBySide : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_StratPositions",
                table: "StratPositions");

            migrationBuilder.DropPrimaryKey(
                name: "PK_StratAssignments",
                table: "StratAssignments");

            migrationBuilder.DropIndex(
                name: "IX_StratAssignments_UserId_TeamId",
                table: "StratAssignments");

            migrationBuilder.AlterColumn<string>(
                name: "Position5",
                table: "Strats",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(500)",
                oldMaxLength: 500,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Position4",
                table: "Strats",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(500)",
                oldMaxLength: 500,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Position3",
                table: "Strats",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(500)",
                oldMaxLength: 500,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Position2",
                table: "Strats",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(500)",
                oldMaxLength: 500,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Position1",
                table: "Strats",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(500)",
                oldMaxLength: 500,
                oldNullable: true);

            // 1 is the T side: what a team had set up so far was one list for both sides.
            migrationBuilder.AddColumn<int>(
                name: "Side",
                table: "StratPositions",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "Side",
                table: "StratAssignments",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddPrimaryKey(
                name: "PK_StratPositions",
                table: "StratPositions",
                columns: new[] { "TeamId", "Side", "Slot" });

            migrationBuilder.AddPrimaryKey(
                name: "PK_StratAssignments",
                table: "StratAssignments",
                columns: new[] { "TeamId", "Side", "Slot" });

            migrationBuilder.CreateIndex(
                name: "IX_StratAssignments_UserId_TeamId_Side",
                table: "StratAssignments",
                columns: new[] { "UserId", "TeamId", "Side" },
                unique: true);

            // CT (2) starts as a copy of it, so the CT strats already written keep their names and players.
            migrationBuilder.Sql("""
                INSERT INTO "StratPositions" ("TeamId", "Side", "Slot", "Name")
                SELECT "TeamId", 2, "Slot", "Name" FROM "StratPositions" WHERE "Side" = 1;
                INSERT INTO "StratAssignments" ("TeamId", "Side", "Slot", "UserId")
                SELECT "TeamId", 2, "Slot", "UserId" FROM "StratAssignments" WHERE "Side" = 1;
                -- A position that was never renamed has no row, and CT now has other default names. Teams that
                -- wrote CT strats, renamed anything or assigned a player so far keep the names they saw.
                INSERT INTO "StratPositions" ("TeamId", "Side", "Slot", "Name")
                SELECT t."TeamId", 2, d."Slot", d."Name"
                FROM (SELECT "TeamId" FROM "Strats" WHERE "Side" = 2
                      UNION SELECT "TeamId" FROM "StratPositions" WHERE "Side" = 1
                      UNION SELECT "TeamId" FROM "StratAssignments" WHERE "Side" = 1) t
                CROSS JOIN (VALUES (1, 'Entry'), (2, 'Second'), (3, 'Support'), (4, 'Lurker'), (5, 'AWP')) d ("Slot", "Name")
                ON CONFLICT DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Back to one list for both sides: the T side's.
            migrationBuilder.Sql("""
                DELETE FROM "StratPositions" WHERE "Side" <> 1;
                DELETE FROM "StratAssignments" WHERE "Side" <> 1;
                """);

            migrationBuilder.DropPrimaryKey(
                name: "PK_StratPositions",
                table: "StratPositions");

            migrationBuilder.DropPrimaryKey(
                name: "PK_StratAssignments",
                table: "StratAssignments");

            migrationBuilder.DropIndex(
                name: "IX_StratAssignments_UserId_TeamId_Side",
                table: "StratAssignments");

            migrationBuilder.DropColumn(
                name: "Side",
                table: "StratPositions");

            migrationBuilder.DropColumn(
                name: "Side",
                table: "StratAssignments");

            migrationBuilder.AlterColumn<string>(
                name: "Position5",
                table: "Strats",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(1000)",
                oldMaxLength: 1000,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Position4",
                table: "Strats",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(1000)",
                oldMaxLength: 1000,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Position3",
                table: "Strats",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(1000)",
                oldMaxLength: 1000,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Position2",
                table: "Strats",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(1000)",
                oldMaxLength: 1000,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Position1",
                table: "Strats",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(1000)",
                oldMaxLength: 1000,
                oldNullable: true);

            migrationBuilder.AddPrimaryKey(
                name: "PK_StratPositions",
                table: "StratPositions",
                columns: new[] { "TeamId", "Slot" });

            migrationBuilder.AddPrimaryKey(
                name: "PK_StratAssignments",
                table: "StratAssignments",
                columns: new[] { "TeamId", "Slot" });

            migrationBuilder.CreateIndex(
                name: "IX_StratAssignments_UserId_TeamId",
                table: "StratAssignments",
                columns: new[] { "UserId", "TeamId" },
                unique: true);
        }
    }
}
