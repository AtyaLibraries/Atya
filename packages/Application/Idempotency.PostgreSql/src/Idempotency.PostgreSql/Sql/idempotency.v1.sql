CREATE SCHEMA IF NOT EXISTS __SCHEMA__;

CREATE TABLE IF NOT EXISTS __SCHEMA__.idempotency_entries (
    key_hash            bytea       PRIMARY KEY CHECK (octet_length(key_hash) = 32),
    key                 text        NOT NULL,
    fence               text        NOT NULL,
    status              smallint    NOT NULL CHECK (status IN (0, 1)),
    request_fingerprint text        NULL,
    value_type          text        NULL,
    result              jsonb       NULL,
    begun_at            timestamptz NOT NULL,
    completed_at        timestamptz NULL,
    expires_at          timestamptz NOT NULL,
    CONSTRAINT idempotency_entries_completed_ck CHECK (
        (status = 1) = (value_type IS NOT NULL AND result IS NOT NULL AND completed_at IS NOT NULL))
);

CREATE INDEX IF NOT EXISTS idempotency_entries_expires_ix ON __SCHEMA__.idempotency_entries (expires_at);

COMMENT ON TABLE __SCHEMA__.idempotency_entries IS 'atya:idempotency:v1';
