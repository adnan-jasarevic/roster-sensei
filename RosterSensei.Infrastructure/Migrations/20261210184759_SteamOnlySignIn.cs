using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RosterSensei.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SteamOnlySignIn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Sign-ins that were linking Steam to an existing account can't be finished any more; they'd
            // expire within 10 minutes anyway.
            migrationBuilder.Sql("DELETE FROM \"SteamSignInStates\";");

            // Invites sent to an email have no link, so nobody could use them any more.
            migrationBuilder.Sql("UPDATE \"TeamInvites\" SET \"Status\" = 3, \"RespondedAt\" = now() WHERE \"Status\" = 0;");

            migrationBuilder.DropForeignKey(
                name: "FK_SteamSignInStates_AspNetUsers_UserId",
                table: "SteamSignInStates");

            migrationBuilder.DropIndex(
                name: "IX_TeamInvites_OnePendingPerUser",
                table: "TeamInvites");

            migrationBuilder.DropIndex(
                name: "IX_SteamSignInStates_UserId",
                table: "SteamSignInStates");

            migrationBuilder.DropColumn(
                name: "TargetUserEmail",
                table: "TeamInvites");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "SteamSignInStates");

            migrationBuilder.RenameColumn(
                name: "TargetUserId",
                table: "TeamInvites",
                newName: "AcceptedByUserId");

            migrationBuilder.AddColumn<string>(
                name: "TokenHash",
                table: "TeamInvites",
                type: "character varying(64)",
                unicode: false,
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BrowserKeyHash",
                table: "SteamSignInStates",
                type: "character varying(64)",
                unicode: false,
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_TeamInvites_TokenHash",
                table: "TeamInvites",
                column: "TokenHash",
                unique: true,
                filter: "\"TokenHash\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM \"SteamSignInStates\";");

            migrationBuilder.DropIndex(
                name: "IX_TeamInvites_TokenHash",
                table: "TeamInvites");

            migrationBuilder.DropColumn(
                name: "TokenHash",
                table: "TeamInvites");

            migrationBuilder.DropColumn(
                name: "BrowserKeyHash",
                table: "SteamSignInStates");

            migrationBuilder.RenameColumn(
                name: "AcceptedByUserId",
                table: "TeamInvites",
                newName: "TargetUserId");

            migrationBuilder.AddColumn<string>(
                name: "TargetUserEmail",
                table: "TeamInvites",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "UserId",
                table: "SteamSignInStates",
                type: "character varying(450)",
                maxLength: 450,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_TeamInvites_OnePendingPerUser",
                table: "TeamInvites",
                columns: new[] { "TeamId", "TargetUserId" },
                unique: true,
                filter: "\"Status\" = 0 AND \"TargetUserId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_SteamSignInStates_UserId",
                table: "SteamSignInStates",
                column: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_SteamSignInStates_AspNetUsers_UserId",
                table: "SteamSignInStates",
                column: "UserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
