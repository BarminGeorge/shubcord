using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace app.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RenameMessageIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameIndex(
                name: "IX_message_server_id",
                table: "message",
                newName: "ix_message_server_id");

            migrationBuilder.RenameIndex(
                name: "IX_message_author_id",
                table: "message",
                newName: "ix_message_author_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameIndex(
                name: "ix_message_server_id",
                table: "message",
                newName: "IX_message_server_id");

            migrationBuilder.RenameIndex(
                name: "ix_message_author_id",
                table: "message",
                newName: "IX_message_author_id");
        }
    }
}
