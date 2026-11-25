INSERT INTO read_model.membership_state (server_id, user_id, occurred_at, event_id, is_member)
VALUES (@server, @user, @occurred, @event, @is_member)
ON CONFLICT (server_id, user_id) DO UPDATE SET
    occurred_at = EXCLUDED.occurred_at, event_id = EXCLUDED.event_id, is_member = EXCLUDED.is_member;
