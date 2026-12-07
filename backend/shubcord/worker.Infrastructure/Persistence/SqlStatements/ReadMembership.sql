SELECT event_id, occurred_at, is_member FROM read_model.membership_state
WHERE server_id = @server AND user_id = @user;
