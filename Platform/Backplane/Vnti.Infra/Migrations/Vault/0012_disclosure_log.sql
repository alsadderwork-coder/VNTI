-- FR-AUD-011: disclosures to verifiers and carriers reported by destination nodes.
CREATE TABLE disclosure_record (
    id uuid PRIMARY KEY,
    traveller_id uuid NOT NULL REFERENCES traveller (id),
    destination text NOT NULL,
    recipient_kind text NOT NULL,
    recipient text NOT NULL,
    purpose text NOT NULL,
    fields text NOT NULL,
    occurred_at timestamptz NOT NULL,
    withheld_legal_basis text NULL,
    recorded_at timestamptz NOT NULL
);
CREATE INDEX ix_disclosure_record_traveller ON disclosure_record (traveller_id, occurred_at);
