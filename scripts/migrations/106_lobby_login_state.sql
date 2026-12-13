CREATE TABLE IF NOT EXISTS tbl_event_notice (
    version       SMALLINT    NOT NULL PRIMARY KEY,
    url           TEXT        NOT NULL DEFAULT '',
    is_visible    BOOLEAN     NOT NULL DEFAULT FALSE,
    updated_date  TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

ALTER TABLE tbl_parm_server ALTER COLUMN fls_opened SET DEFAULT TRUE;
UPDATE tbl_parm_server SET fls_opened = TRUE WHERE svr_no = 1;
