CREATE TABLE IF NOT EXISTS char_jump_up (
    char_uid        BIGINT       PRIMARY KEY,
    account_id      BIGINT       NOT NULL,
    level_before    INTEGER      NOT NULL,
    tm_level_before INTEGER      NOT NULL,
    jumped_at       TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS char_jump_up_account_idx ON char_jump_up (account_id);
