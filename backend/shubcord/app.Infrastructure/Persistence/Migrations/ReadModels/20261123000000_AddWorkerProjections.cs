using app.Infrastructure.Persistence.ReadModels;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace app.Infrastructure.Persistence.Migrations.ReadModels;

[DbContext(typeof(ReadModelDbContext))]
[Migration("20261123000000_AddWorkerProjections")]
public sealed class AddWorkerProjections : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE read_model.channel_message_counter RENAME TO server_channel;
            ALTER TABLE read_model.server_event RENAME TO server_journal_entry;
            ALTER TABLE read_model.server_channel
                ADD COLUMN channel_name varchar(100),
                ADD COLUMN created_at timestamptz;

            -- Preserve the previous App's read paths during the rollout.
            CREATE VIEW read_model.channel_message_counter AS
                SELECT channel_id, server_id, total_count, active_count FROM read_model.server_channel;
            CREATE VIEW read_model.server_event AS SELECT * FROM read_model.server_journal_entry;

            CREATE TABLE read_model.user_server (
                user_id uuid NOT NULL,
                server_id uuid NOT NULL,
                server_name varchar(100),
                joined_at timestamptz NOT NULL,
                PRIMARY KEY (user_id, server_id)
            );
            CREATE INDEX ix_user_server_server_id ON read_model.user_server (server_id);
            CREATE INDEX ix_server_channel_server_id_created_at
                ON read_model.server_channel (server_id, created_at, channel_id);

            CREATE TABLE read_model.server_member_view (
                server_id uuid NOT NULL,
                user_id uuid NOT NULL,
                display_name varchar(64),
                is_owner boolean NOT NULL,
                joined_at timestamptz NOT NULL,
                PRIMARY KEY (server_id, user_id)
            );
            CREATE TABLE read_model.membership_state (
                server_id uuid NOT NULL,
                user_id uuid NOT NULL,
                occurred_at timestamptz NOT NULL,
                event_id uuid NOT NULL,
                is_member boolean NOT NULL,
                PRIMARY KEY (server_id, user_id)
            );
            CREATE TABLE read_model.channel_message (
                message_id uuid PRIMARY KEY,
                channel_id uuid NOT NULL,
                server_id uuid NOT NULL,
                author_id uuid NOT NULL,
                author_display_name varchar(64),
                body text,
                created_at timestamptz NOT NULL,
                edited_at timestamptz,
                deleted_at timestamptz,
                revision integer NOT NULL
            );
            CREATE INDEX ix_channel_message_channel_id_created_at
                ON read_model.channel_message (channel_id, created_at DESC, message_id DESC);

            CREATE TABLE read_model.server_invite (
                invite_id uuid PRIMARY KEY,
                server_id uuid NOT NULL,
                created_by uuid NOT NULL,
                creator_display_name varchar(64),
                created_at timestamptz NOT NULL,
                expires_at timestamptz NOT NULL
            );
            CREATE INDEX ix_server_invite_server_id ON read_model.server_invite (server_id);

            CREATE TABLE read_model.message_state (
                message_id uuid PRIMARY KEY,
                server_id uuid NOT NULL,
                channel_id uuid NOT NULL,
                revision integer NOT NULL,
                is_deleted boolean NOT NULL,
                updated_at timestamptz NOT NULL
            );
            CREATE INDEX ix_message_state_channel_id ON read_model.message_state (channel_id);

            -- The migration seeds existing data before the Worker starts consuming events.
            LOCK TABLE public.user_profile, public.server, public.channel, public.server_member, public.invite,
                public.message IN SHARE MODE;
            INSERT INTO read_model.user_server (user_id, server_id, server_name, joined_at)
            SELECT member.user_id, member.server_id, server.name, member.joined_at
            FROM public.server_member member JOIN public.server server ON server.id = member.server_id;
            INSERT INTO read_model.server_member_view (server_id, user_id, display_name, is_owner, joined_at)
            SELECT member.server_id, member.user_id, profile.display_name, server.owner_id = member.user_id, member.joined_at
            FROM public.server_member member
            JOIN public.server server ON server.id = member.server_id
            JOIN public.user_profile profile ON profile.id = member.user_id;
            INSERT INTO read_model.membership_state (server_id, user_id, occurred_at, event_id, is_member)
            SELECT server_id, user_id, joined_at, '00000000-0000-0000-0000-000000000000', true FROM public.server_member;

            INSERT INTO read_model.server_channel (channel_id, server_id, channel_name, created_at, total_count, active_count)
            SELECT channel.id, channel.server_id, channel.name, channel.created_at,
                count(message.id), count(message.id) FILTER (WHERE message.deleted_at IS NULL)
            FROM public.channel channel LEFT JOIN public.message message ON message.channel_id = channel.id
            GROUP BY channel.id
            ON CONFLICT (channel_id) DO UPDATE SET channel_name = EXCLUDED.channel_name, created_at = EXCLUDED.created_at,
                total_count = EXCLUDED.total_count, active_count = EXCLUDED.active_count;
            INSERT INTO read_model.channel_message
                (message_id, channel_id, server_id, author_id, author_display_name, body, created_at, edited_at, deleted_at, revision)
            SELECT message.id, message.channel_id, message.server_id, message.author_id, profile.display_name,
                message.body, message.created_at, message.edited_at, message.deleted_at, message.revision
            FROM public.message message JOIN public.user_profile profile ON profile.id = message.author_id;
            INSERT INTO read_model.message_state (message_id, server_id, channel_id, revision, is_deleted, updated_at)
            SELECT id, server_id, channel_id, revision, deleted_at IS NOT NULL, now() FROM public.message;
            INSERT INTO read_model.server_invite (invite_id, server_id, created_by, creator_display_name, created_at, expires_at)
            SELECT invite.id, invite.server_id, invite.created_by, profile.display_name, invite.created_at, invite.expires_at
            FROM public.invite invite JOIN public.user_profile profile ON profile.id = invite.created_by;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP VIEW read_model.channel_message_counter, read_model.server_event;
            DROP TABLE read_model.user_server, read_model.server_member_view, read_model.membership_state,
                read_model.channel_message, read_model.server_invite, read_model.message_state;
            ALTER TABLE read_model.server_channel DROP COLUMN channel_name, DROP COLUMN created_at;
            ALTER TABLE read_model.server_channel RENAME TO channel_message_counter;
            ALTER TABLE read_model.server_journal_entry RENAME TO server_event;
            """);
    }
}
