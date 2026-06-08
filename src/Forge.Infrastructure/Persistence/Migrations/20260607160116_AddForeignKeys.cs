using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Forge.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddForeignKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddForeignKey(
                name: "FK_jira_exports_sessions_session_id",
                table: "jira_exports",
                column: "session_id",
                principalTable: "sessions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_messages_sessions_session_id",
                table: "messages",
                column: "session_id",
                principalTable: "sessions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_spec_versions_sessions_session_id",
                table: "spec_versions",
                column: "session_id",
                principalTable: "sessions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_jira_exports_sessions_session_id",
                table: "jira_exports");

            migrationBuilder.DropForeignKey(
                name: "FK_messages_sessions_session_id",
                table: "messages");

            migrationBuilder.DropForeignKey(
                name: "FK_spec_versions_sessions_session_id",
                table: "spec_versions");
        }
    }
}
