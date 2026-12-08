CREATE SCHEMA IF NOT EXISTS __SCHEMA__;

CREATE TABLE IF NOT EXISTS __SCHEMA__.outbox_messages (
    id                       text        PRIMARY KEY,
    contract_name            text        NOT NULL,
    schema_version           integer     NOT NULL CHECK (schema_version > 0),
    payload                  text        NOT NULL,
    message_id               text        NOT NULL,
    correlation_id           text        NULL,
    headers                  jsonb       NOT NULL DEFAULT '{}'::jsonb,
    occurred_at              timestamptz NOT NULL,
    status                   smallint    NOT NULL CHECK (status IN (0, 1, 2, 3)),
    attempt_count            integer     NOT NULL DEFAULT 0 CHECK (attempt_count >= 0),
    next_attempt_at          timestamptz NOT NULL,
    published_at             timestamptz NULL,
    last_attempt_at          timestamptz NULL,
    last_failure_type        text        NULL,
    last_failure_description text        NULL,
    last_failure_handle      text        NULL,
    claim_owner              text        NULL,
    claim_token              text        NULL,
    claim_lease_expires_at   timestamptz NULL,
    CONSTRAINT outbox_messages_claim_ck CHECK (
        (status = 3) = (claim_owner IS NOT NULL AND claim_token IS NOT NULL AND claim_lease_expires_at IS NOT NULL))
);

CREATE INDEX IF NOT EXISTS outbox_messages_claimable_ix
    ON __SCHEMA__.outbox_messages (next_attempt_at, occurred_at, id) WHERE status IN (0, 3);
CREATE INDEX IF NOT EXISTS outbox_messages_claim_token_ix
    ON __SCHEMA__.outbox_messages (claim_token) WHERE status = 3;
CREATE INDEX IF NOT EXISTS outbox_messages_published_ix
    ON __SCHEMA__.outbox_messages (published_at) WHERE status = 1;
CREATE INDEX IF NOT EXISTS outbox_messages_failed_ix
    ON __SCHEMA__.outbox_messages (last_attempt_at) WHERE status = 2;

COMMENT ON TABLE __SCHEMA__.outbox_messages IS 'atya:outbox:v1';
