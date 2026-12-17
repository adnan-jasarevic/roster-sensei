using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace RosterSensei.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCalendarFeeds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "FeedId",
                table: "TeamEvents",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MatchId",
                table: "TeamEvents",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "TeamCalendarFeeds",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TeamId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    ProtectedUrl = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    UrlHint = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    EventTypeId = table.Column<int>(type: "integer", nullable: false),
                    CreateMatches = table.Column<bool>(type: "boolean", nullable: false),
                    TimeZone = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedByUserId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastAttemptAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastSyncedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastError = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TeamCalendarFeeds", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TeamCalendarFeeds_TeamEventTypes_EventTypeId",
                        column: x => x.EventTypeId,
                        principalTable: "TeamEventTypes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TeamCalendarFeeds_Teams_TeamId",
                        column: x => x.TeamId,
                        principalTable: "Teams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TeamEvents_FeedId",
                table: "TeamEvents",
                column: "FeedId");

            migrationBuilder.CreateIndex(
                name: "IX_TeamEvents_MatchId",
                table: "TeamEvents",
                column: "MatchId");

            migrationBuilder.CreateIndex(
                name: "IX_TeamCalendarFeeds_EventTypeId",
                table: "TeamCalendarFeeds",
                column: "EventTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_TeamCalendarFeeds_TeamId",
                table: "TeamCalendarFeeds",
                column: "TeamId");

            migrationBuilder.AddForeignKey(
                name: "FK_TeamEvents_Matches_MatchId",
                table: "TeamEvents",
                column: "MatchId",
                principalTable: "Matches",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_TeamEvents_TeamCalendarFeeds_FeedId",
                table: "TeamEvents",
                column: "FeedId",
                principalTable: "TeamCalendarFeeds",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_TeamEvents_Matches_MatchId",
                table: "TeamEvents");

            migrationBuilder.DropForeignKey(
                name: "FK_TeamEvents_TeamCalendarFeeds_FeedId",
                table: "TeamEvents");

            migrationBuilder.DropTable(
                name: "TeamCalendarFeeds");

            migrationBuilder.DropIndex(
                name: "IX_TeamEvents_FeedId",
                table: "TeamEvents");

            migrationBuilder.DropIndex(
                name: "IX_TeamEvents_MatchId",
                table: "TeamEvents");

            migrationBuilder.DropColumn(
                name: "FeedId",
                table: "TeamEvents");

            migrationBuilder.DropColumn(
                name: "MatchId",
                table: "TeamEvents");
        }
    }
}
