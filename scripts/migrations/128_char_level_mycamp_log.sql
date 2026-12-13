CREATE TABLE IF NOT EXISTS char_level_mycamp_log (
    char_uid    BIGINT       NOT NULL REFERENCES characters(character_id) ON DELETE CASCADE,
    char_level  SMALLINT     NOT NULL,
    given_at    TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    PRIMARY KEY (char_uid, char_level)
);
