ALTER TABLE accounts
    ADD COLUMN IF NOT EXISTS acc_game_login_index INTEGER,
    ADD COLUMN IF NOT EXISTS acc_game_login_crc   INTEGER;
