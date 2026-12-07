INSERT INTO read_model.server_member_view AS existing (server_id, user_id, display_name, is_owner, joined_at)
VALUES (@server, @user, @display_name, @is_owner, @occurred)
ON CONFLICT (server_id, user_id) DO UPDATE SET
    display_name = COALESCE(EXCLUDED.display_name, existing.display_name),
    is_owner = existing.is_owner OR EXCLUDED.is_owner,
    joined_at = EXCLUDED.joined_at;
