INSERT INTO read_model.server_channel AS channel
    (channel_id, server_id, channel_name, created_at, total_count, active_count)
VALUES (@id, @server, @name, @created, 0, 0)
ON CONFLICT (channel_id) DO UPDATE
    SET channel_name = COALESCE(channel.channel_name, EXCLUDED.channel_name),
        created_at = COALESCE(channel.created_at, EXCLUDED.created_at)
    WHERE channel.channel_name IS NULL OR channel.created_at IS NULL;
