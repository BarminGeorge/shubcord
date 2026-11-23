using System;
using Microsoft.EntityFrameworkCore.Migrations;
using app.Application.Models;

#nullable disable

namespace app.Infrastructure.Persistence.Migrations.ReadModels
{
    /// <inheritdoc />
    public partial class ReadModelInitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "read_model");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:Enum:read_model.server_event_type", "unknown,server_created,channel_created,invite_created,member_joined,member_left,message_edited,message_deleted");

            migrationBuilder.CreateTable(
                name: "channel_message_counter",
                schema: "read_model",
                columns: table => new
                {
                    channel_id = table.Column<Guid>(type: "uuid", nullable: false),
                    server_id = table.Column<Guid>(type: "uuid", nullable: false),
                    total_count = table.Column<long>(type: "bigint", nullable: false),
                    active_count = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_channel_message_counter", x => x.channel_id);
                });

            migrationBuilder.CreateTable(
                name: "server_event",
                schema: "read_model",
                columns: table => new
                {
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    server_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    type = table.Column<ServerEventType>(type: "read_model.server_event_type", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_display_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    channel_id = table.Column<Guid>(type: "uuid", nullable: true),
                    channel_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    payload = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_server_event", x => x.event_id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_channel_message_counter_server_id",
                schema: "read_model",
                table: "channel_message_counter",
                column: "server_id");

            migrationBuilder.CreateIndex(
                name: "ix_server_event_server_id_occurred_at_event_id",
                schema: "read_model",
                table: "server_event",
                columns: new[] { "server_id", "occurred_at", "event_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "channel_message_counter",
                schema: "read_model");

            migrationBuilder.DropTable(
                name: "server_event",
                schema: "read_model");

            migrationBuilder.Sql("DROP TYPE IF EXISTS read_model.server_event_type;");
        }
    }
}
