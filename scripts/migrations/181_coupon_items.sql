CREATE TABLE IF NOT EXISTS coupon_item_index (
    item_index  INTEGER   PRIMARY KEY,
    item_type   SMALLINT  NOT NULL CHECK (item_type IN (1, 2))
);

INSERT INTO coupon_item_index (item_index, item_type) VALUES (63158, 1), (19869, 2)
ON CONFLICT (item_index) DO NOTHING;

ALTER TABLE tbl_slot_coupon ADD COLUMN IF NOT EXISTS sell_code BIGINT NOT NULL DEFAULT 0;
