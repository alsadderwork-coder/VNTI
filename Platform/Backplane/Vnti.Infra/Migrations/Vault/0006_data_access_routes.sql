-- Hub routing records of cross-country data requests (FR-FED-006). No released data is stored here.
CREATE TABLE data_access_route (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    traveller_id uuid NOT NULL REFERENCES traveller (id),
    requester_country text NOT NULL CHECK (requester_country ~ '^[A-Z]{2}$'),
    source_country text NOT NULL CHECK (source_country ~ '^[A-Z]{2}$' AND source_country <> requester_country),
    purpose text NOT NULL,
    legal_basis text NOT NULL,
    scope text NOT NULL,
    requested_by text NOT NULL,
    forwarded_at timestamptz NOT NULL,
    outcome text NULL CHECK (outcome IN ('Released', 'Refused', 'Undeliverable')),
    responded_at timestamptz NULL
);
CREATE INDEX ix_data_access_route_traveller ON data_access_route (traveller_id, forwarded_at);
