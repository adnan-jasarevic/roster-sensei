using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RosterSensei.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RemoveFeedbackOfDeletedAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Deleting an account used to leave its feedback behind. The user row stays with "DeletedAt" set.
            migrationBuilder.Sql("""
                DELETE FROM "Feedback" f USING "AspNetUsers" u
                WHERE u."Id" = f."UserId" AND u."DeletedAt" IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to undo: the deleted messages can't be brought back.
        }
    }
}
