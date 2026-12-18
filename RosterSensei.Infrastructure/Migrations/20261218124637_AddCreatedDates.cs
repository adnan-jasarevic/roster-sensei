using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RosterSensei.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCreatedDates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedAt",
                table: "Matches",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedAt",
                table: "AspNetUsers",
                type: "timestamp with time zone",
                nullable: true);

            // Existing accounts get the date of the first thing they're known to have done. It can be later than
            // the real sign-up, and stays empty when there is nothing to go by. LEAST skips nulls.
            migrationBuilder.Sql("""
                UPDATE "AspNetUsers" u SET "CreatedAt" = LEAST(
                    (SELECT MIN("JoinedAt") FROM "TeamMembers" WHERE "UserId" = u."Id"),
                    (SELECT MIN("CreatedAt") FROM "RefreshTokens" WHERE "UserId" = u."Id"),
                    (SELECT MIN("CreatedAt") FROM "TeamInvites" WHERE "SenderUserId" = u."Id"),
                    (SELECT MIN("RespondedAt") FROM "TeamInvites" WHERE "AcceptedByUserId" = u."Id"),
                    (SELECT MIN("CreatedAt") FROM "TeamEvents" WHERE "CreatedByUserId" = u."Id"),
                    (SELECT MIN("ImportedAt") FROM "MatchDemoImports" WHERE "ImportedByUserId" = u."Id"),
                    (SELECT MIN("UpdatedAt") FROM "MapRatings" WHERE "UserId" = u."Id"),
                    (SELECT MIN("UpdatedAt") FROM "UserAvailabilities" WHERE "UserId" = u."Id"),
                    (SELECT MIN("CreatedAt") FROM "Notifications" WHERE "UserId" = u."Id"),
                    (SELECT MIN("CreatedAt") FROM "Feedback" WHERE "UserId" = u."Id"));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "AspNetUsers");
        }
    }
}
