SELECT pg_advisory_xact_lock(hashtextextended(CAST(@server AS text) || CAST(@user AS text), 1));
