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
