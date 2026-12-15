-- Screening provenance and officer resolution (FR-SEC-002, 004, 005, 010).
CREATE TABLE screening_hit (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    application_id uuid NOT NULL REFERENCES destination_application (id),
    check_id uuid NOT NULL REFERENCES external_check (id),
    source text NOT NULL,
    source_kind text NOT NULL CHECK (source_kind IN ('Official', 'Commercial')),
    list_version text NOT NULL,
    match_type text NOT NULL CHECK (match_type IN ('match', 'possibleMatch')),
    confidence numeric(18,4) NOT NULL CHECK (confidence >= 0 AND confidence <= 1),
    match_attributes text NOT NULL,
    signature text NOT NULL,
    observed_at timestamptz NOT NULL,
    status text NOT NULL CHECK (status IN ('Unresolved', 'Confirmed', 'FalsePositive', 'Stale')),
    resolved_by text NULL,
    resolution text NULL,
    resolved_at timestamptz NULL,
    CHECK ((status = 'Unresolved') = (resolved_at IS NULL))
);
CREATE INDEX ix_screening_hit_application ON screening_hit (application_id, observed_at);
