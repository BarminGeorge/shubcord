INSERT INTO read_model.server_invite (invite_id, server_id, created_by, creator_display_name, created_at, expires_at)
VALUES (@id, @server, @creator, @name, @created, @expires)
ON CONFLICT (invite_id) DO NOTHING;
