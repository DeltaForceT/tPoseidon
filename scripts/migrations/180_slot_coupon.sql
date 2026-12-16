CREATE TABLE IF NOT EXISTS tbl_slot_coupon (
    coupon_code   BIGSERIAL    PRIMARY KEY,
    account_code  BIGINT       NOT NULL REFERENCES accounts(account_id) ON DELETE CASCADE,
    created_date  TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    coupon_used   BOOLEAN      NOT NULL DEFAULT FALSE,
    used_date     TIMESTAMPTZ  NULL
);

CREATE INDEX IF NOT EXISTS tbl_slot_coupon_account_idx ON tbl_slot_coupon (account_code, coupon_used);
