UPDATE read_model.user_server SET server_name = @name
WHERE server_id = @server AND server_name IS NULL;
