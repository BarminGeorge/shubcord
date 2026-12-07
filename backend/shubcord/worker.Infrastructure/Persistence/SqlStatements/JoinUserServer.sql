INSERT INTO read_model.user_server AS existing (user_id, server_id, server_name, joined_at)
VALUES (@user, @server, COALESCE(@server_name, (
    SELECT server_name FROM read_model.user_server WHERE server_id = @server AND server_name IS NOT NULL LIMIT 1
)), @occurred)
ON CONFLICT (user_id, server_id) DO UPDATE SET
    server_name = COALESCE(EXCLUDED.server_name, existing.server_name),
    joined_at = EXCLUDED.joined_at;
