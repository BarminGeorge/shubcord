INSERT INTO read_model.message_state (message_id, server_id, channel_id, revision, is_deleted, updated_at)
VALUES (@id, @server, @channel, @revision, @deleted IS NOT NULL, now())
ON CONFLICT (message_id) DO UPDATE SET
    revision = EXCLUDED.revision, is_deleted = EXCLUDED.is_deleted, updated_at = EXCLUDED.updated_at;
