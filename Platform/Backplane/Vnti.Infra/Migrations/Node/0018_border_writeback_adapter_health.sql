-- FR-INT-002: write-back of authorisations to the national border system, with retry state per authorisation.
ALTER TABLE authorisation
    ADD COLUMN border_revision integer NOT NULL DEFAULT 0,
    ADD COLUMN border_synced_revision integer NULL,
    ADD COLUMN border_synced_at timestamptz NULL,
    ADD COLUMN border_reference text NULL,
    ADD COLUMN border_sync_due_at timestamptz NULL,
    ADD COLUMN border_sync_attempts integer NOT NULL DEFAULT 0,
    ADD COLUMN border_sync_error text NULL;
CREATE INDEX ix_authorisation_border_due ON authorisation (border_sync_due_at) WHERE border_sync_due_at IS NOT NULL;

-- FR-INT-007: outcome counts per outbound adapter (no request or response content).
CREATE TABLE adapter_health (
    adapter_id text PRIMARY KEY,
    succeeded bigint NOT NULL,
    failed bigint NOT NULL,
    consecutive_failures integer NOT NULL,
    last_success_at timestamptz NULL,
    last_failure_at timestamptz NULL,
    last_error text NULL,
    updated_at timestamptz NOT NULL
);

CREATE TABLE adapter_call_hour (
    adapter_id text NOT NULL,
    hour timestamptz NOT NULL,
    succeeded integer NOT NULL,
    failed integer NOT NULL,
    PRIMARY KEY (adapter_id, hour)
);
