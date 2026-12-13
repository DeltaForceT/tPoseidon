CREATE TABLE IF NOT EXISTS char_drill_digup_rank (
    log_seq     BIGSERIAL    PRIMARY KEY,
    char_uid    BIGINT       NOT NULL,
    depth_sum   INTEGER      NOT NULL,
    find_count  INTEGER      NOT NULL,
    reported_at TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS char_drill_digup_rank_char_idx
    ON char_drill_digup_rank (char_uid);
