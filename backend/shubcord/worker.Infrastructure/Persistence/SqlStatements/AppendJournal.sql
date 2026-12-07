INSERT INTO read_model.server_journal_entry
    (event_id, server_id, occurred_at, type, actor_id, actor_display_name, channel_id, channel_name, payload)
VALUES (@event, @server, @occurred, CAST(@type AS read_model.server_event_type), @actor,
    COALESCE(@actor_name, (
        SELECT display_name FROM read_model.server_member_view WHERE server_id = @server AND user_id = @actor
    )), @channel, COALESCE(@channel_name, (
        SELECT channel_name FROM read_model.server_channel WHERE channel_id = @channel
    )), @payload)
ON CONFLICT (event_id) DO NOTHING;
