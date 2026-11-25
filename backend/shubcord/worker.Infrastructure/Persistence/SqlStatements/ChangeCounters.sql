INSERT INTO read_model.server_channel AS channel (channel_id, server_id, total_count, active_count)
VALUES (@channel, @server, @total, @active)
ON CONFLICT (channel_id) DO UPDATE SET
    total_count = channel.total_count + EXCLUDED.total_count,
    active_count = channel.active_count + EXCLUDED.active_count;
