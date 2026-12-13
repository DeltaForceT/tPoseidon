CREATE TABLE IF NOT EXISTS tbl_sleep_coupon (
    coupon_code   BIGSERIAL    PRIMARY KEY,
    account_code  BIGINT       NOT NULL REFERENCES accounts(account_id) ON DELETE CASCADE,
    created_date  TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    coupon_used   BOOLEAN      NOT NULL DEFAULT FALSE,
    used_date     TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    sleep_world   SMALLINT     NOT NULL DEFAULT 0,
    sell_code     BIGINT       NOT NULL DEFAULT 0
);

CREATE INDEX IF NOT EXISTS tbl_sleep_coupon_account_idx ON tbl_sleep_coupon (account_code, coupon_used);

CREATE TABLE IF NOT EXISTS tbl_sleep_char (
    sleep_seq     BIGSERIAL    PRIMARY KEY,
    char_uid      BIGINT       NOT NULL REFERENCES characters(character_id) ON DELETE CASCADE,
    char_name     VARCHAR(20)  NOT NULL,
    coupon_code   BIGINT       NOT NULL,
    sleep_date    TIMESTAMPTZ  NOT NULL,
    wakeup_date   TIMESTAMPTZ  NULL,
    wakeup_slot   SMALLINT     NULL
);

CREATE INDEX IF NOT EXISTS tbl_sleep_char_char_idx ON tbl_sleep_char (char_uid) WHERE wakeup_date IS NULL;

CREATE TABLE IF NOT EXISTS char_hack_info (
    char_uid      BIGINT       PRIMARY KEY REFERENCES characters(character_id) ON DELETE CASCADE,
    hack_index    SMALLINT     NOT NULL,
    hack_created  TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);
