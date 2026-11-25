INSERT INTO read_model.channel_message AS existing
    (message_id, server_id, channel_id, author_id, author_display_name, body, created_at, edited_at, deleted_at, revision)
VALUES (@id, @server, @channel, @author, @name, @body, @created, @edited, @deleted, @revision)
ON CONFLICT (message_id) DO UPDATE SET
    author_display_name = COALESCE(EXCLUDED.author_display_name, existing.author_display_name),
    body = EXCLUDED.body, edited_at = EXCLUDED.edited_at, deleted_at = EXCLUDED.deleted_at, revision = EXCLUDED.revision;
