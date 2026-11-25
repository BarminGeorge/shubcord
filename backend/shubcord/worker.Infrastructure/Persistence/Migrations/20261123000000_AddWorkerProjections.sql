CREATE SCHEMA IF NOT EXISTS read_model;

DO $migration$
BEGIN
    IF NOT EXISTS (
        SELECT 1
        FROM pg_type type
        JOIN pg_namespace namespace ON namespace.oid = type.typnamespace
        WHERE namespace.nspname = 'read_model' AND type.typname = 'server_event_type'
    ) THEN
        CREATE TYPE read_model.server_event_type AS ENUM (
            'unknown',
            'server_created',
            'channel_created',
            'invite_created',
            'member_joined',
            'member_left',
            'message_edited',
            'message_deleted'
        );
    END IF;
END;
$migration$;

-- Adopt the legacy schema if App created read_model before worker took ownership.
DO $migration$
DECLARE
    adopted_channels boolean := false;
    adopted_journal boolean := false;
BEGIN
    IF EXISTS (
        SELECT 1
        FROM pg_class relation
        JOIN pg_namespace namespace ON namespace.oid = relation.relnamespace
        WHERE namespace.nspname = 'read_model'
            AND relation.relname = 'channel_message_counter'
            AND relation.relkind = 'r'
    ) AND NOT EXISTS (
        SELECT 1
        FROM pg_class relation
        JOIN pg_namespace namespace ON namespace.oid = relation.relnamespace
        WHERE namespace.nspname = 'read_model'
            AND relation.relname = 'server_channel'
            AND relation.relkind = 'r'
    ) THEN
        ALTER TABLE read_model.channel_message_counter RENAME TO server_channel;
        adopted_channels := true;
    END IF;

    IF EXISTS (
        SELECT 1
        FROM pg_class relation
        JOIN pg_namespace namespace ON namespace.oid = relation.relnamespace
        WHERE namespace.nspname = 'read_model'
            AND relation.relname = 'server_event'
            AND relation.relkind = 'r'
    ) AND NOT EXISTS (
        SELECT 1
        FROM pg_class relation
        JOIN pg_namespace namespace ON namespace.oid = relation.relnamespace
        WHERE namespace.nspname = 'read_model'
            AND relation.relname = 'server_journal_entry'
            AND relation.relkind = 'r'
    ) THEN
        ALTER TABLE read_model.server_event RENAME TO server_journal_entry;
        adopted_journal := true;
    END IF;

    -- Keep the previous App read paths working while its old replicas roll over.
    IF adopted_channels THEN
        CREATE OR REPLACE VIEW read_model.channel_message_counter AS
            SELECT channel_id, server_id, total_count, active_count FROM read_model.server_channel;
    END IF;

    IF adopted_journal THEN
        CREATE OR REPLACE VIEW read_model.server_event AS
            SELECT * FROM read_model.server_journal_entry;
    END IF;
END;
$migration$;

CREATE TABLE IF NOT EXISTS read_model.server_channel (
    channel_id uuid PRIMARY KEY,
    server_id uuid NOT NULL,
    channel_name varchar(100),
    created_at timestamptz,
    total_count bigint NOT NULL DEFAULT 0,
    active_count bigint NOT NULL DEFAULT 0
);
ALTER TABLE read_model.server_channel ADD COLUMN IF NOT EXISTS channel_name varchar(100);
ALTER TABLE read_model.server_channel ADD COLUMN IF NOT EXISTS created_at timestamptz;

CREATE TABLE IF NOT EXISTS read_model.server_journal_entry (
    event_id uuid PRIMARY KEY,
    server_id uuid NOT NULL,
    occurred_at timestamptz NOT NULL,
    type read_model.server_event_type NOT NULL,
    actor_id uuid NOT NULL,
    actor_display_name varchar(64),
    channel_id uuid,
    channel_name varchar(100),
    payload jsonb NOT NULL
);

CREATE TABLE IF NOT EXISTS read_model.user_server (
    user_id uuid NOT NULL,
    server_id uuid NOT NULL,
    server_name varchar(100),
    joined_at timestamptz NOT NULL,
    PRIMARY KEY (user_id, server_id)
);

CREATE TABLE IF NOT EXISTS read_model.server_member_view (
    server_id uuid NOT NULL,
    user_id uuid NOT NULL,
    display_name varchar(64),
    is_owner boolean NOT NULL,
    joined_at timestamptz NOT NULL,
    PRIMARY KEY (server_id, user_id)
);

CREATE TABLE IF NOT EXISTS read_model.membership_state (
    server_id uuid NOT NULL,
    user_id uuid NOT NULL,
    occurred_at timestamptz NOT NULL,
    event_id uuid NOT NULL,
    is_member boolean NOT NULL,
    PRIMARY KEY (server_id, user_id)
);

CREATE TABLE IF NOT EXISTS read_model.channel_message (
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

CREATE TABLE IF NOT EXISTS read_model.server_invite (
    invite_id uuid PRIMARY KEY,
    server_id uuid NOT NULL,
    created_by uuid NOT NULL,
    creator_display_name varchar(64),
    created_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL
);

CREATE TABLE IF NOT EXISTS read_model.message_state (
    message_id uuid PRIMARY KEY,
    server_id uuid NOT NULL,
    channel_id uuid NOT NULL,
    revision integer NOT NULL,
    is_deleted boolean NOT NULL,
    updated_at timestamptz NOT NULL
);

CREATE INDEX IF NOT EXISTS ix_user_server_server_id ON read_model.user_server (server_id);
CREATE INDEX IF NOT EXISTS ix_server_channel_server_id_created_at
    ON read_model.server_channel (server_id, created_at, channel_id);
CREATE INDEX IF NOT EXISTS ix_channel_message_channel_id_created_at
    ON read_model.channel_message (channel_id, created_at DESC, message_id DESC);
CREATE INDEX IF NOT EXISTS ix_server_invite_server_id ON read_model.server_invite (server_id);
CREATE INDEX IF NOT EXISTS ix_message_state_channel_id ON read_model.message_state (channel_id);
CREATE INDEX IF NOT EXISTS ix_server_journal_entry_server_id_occurred_at
    ON read_model.server_journal_entry (server_id, occurred_at, event_id);

-- Seed the projections before the worker starts consuming events.
LOCK TABLE public.user_profile, public.server, public.channel, public.server_member, public.invite,
    public.message IN SHARE MODE;

INSERT INTO read_model.user_server (user_id, server_id, server_name, joined_at)
SELECT member.user_id, member.server_id, server.name, member.joined_at
FROM public.server_member member JOIN public.server server ON server.id = member.server_id
ON CONFLICT (user_id, server_id) DO NOTHING;

INSERT INTO read_model.server_member_view (server_id, user_id, display_name, is_owner, joined_at)
SELECT member.server_id, member.user_id, profile.display_name, server.owner_id = member.user_id, member.joined_at
FROM public.server_member member
JOIN public.server server ON server.id = member.server_id
JOIN public.user_profile profile ON profile.id = member.user_id
ON CONFLICT (server_id, user_id) DO NOTHING;

INSERT INTO read_model.membership_state (server_id, user_id, occurred_at, event_id, is_member)
SELECT server_id, user_id, joined_at, '00000000-0000-0000-0000-000000000000', true FROM public.server_member
ON CONFLICT (server_id, user_id) DO NOTHING;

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
FROM public.message message JOIN public.user_profile profile ON profile.id = message.author_id
ON CONFLICT (message_id) DO NOTHING;

INSERT INTO read_model.message_state (message_id, server_id, channel_id, revision, is_deleted, updated_at)
SELECT id, server_id, channel_id, revision, deleted_at IS NOT NULL, now() FROM public.message
ON CONFLICT (message_id) DO NOTHING;

INSERT INTO read_model.server_invite (invite_id, server_id, created_by, creator_display_name, created_at, expires_at)
SELECT invite.id, invite.server_id, invite.created_by, profile.display_name, invite.created_at, invite.expires_at
FROM public.invite invite JOIN public.user_profile profile ON profile.id = invite.created_by
ON CONFLICT (invite_id) DO NOTHING;
