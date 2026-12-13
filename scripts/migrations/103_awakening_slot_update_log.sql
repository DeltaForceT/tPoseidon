CREATE TABLE IF NOT EXISTS char_awakening_slot_update_log (
    log_seq               BIGSERIAL    PRIMARY KEY,
    char_uid              BIGINT       NOT NULL,
    before_slot_max_count SMALLINT     NOT NULL,
    after_slot_max_count  SMALLINT     NOT NULL,
    updated_at            TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS char_awakening_slot_update_log_char_idx
    ON char_awakening_slot_update_log (char_uid);
