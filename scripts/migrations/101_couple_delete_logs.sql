CREATE TABLE IF NOT EXISTS couple_delete_quest_history_log (
    log_seq              BIGSERIAL    PRIMARY KEY,
    couple_code          BIGINT       NOT NULL,
    char_uid             BIGINT       NOT NULL,
    quest_type           SMALLINT     NOT NULL,
    quest_id             INTEGER      NOT NULL,
    com_count            SMALLINT     NOT NULL,
    monster_id           INTEGER      NOT NULL,
    kill_count           SMALLINT     NOT NULL,
    record_time          INTEGER      NOT NULL,
    quest_completed_date TIMESTAMPTZ  NOT NULL,
    created_at           TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS couple_delete_quest_history_log_couple_idx
    ON couple_delete_quest_history_log (couple_code);

CREATE TABLE IF NOT EXISTS couple_delete_skill_log (
    log_seq        BIGSERIAL    PRIMARY KEY,
    couple_code    BIGINT       NOT NULL,
    char_uid       BIGINT       NOT NULL,
    skill_id       INTEGER      NOT NULL,
    skill_level    INTEGER      NOT NULL,
    skill_updated  TIMESTAMPTZ  NOT NULL,
    created_at     TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS couple_delete_skill_log_couple_idx
    ON couple_delete_skill_log (couple_code);
