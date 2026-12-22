-- ADR-074: the home service's copy of each entry right a destination reported, for the app and the trip check.
CREATE TABLE traveller_entry_right (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    traveller_id uuid NOT NULL REFERENCES traveller (id),
    draft_id uuid NOT NULL REFERENCES destination_draft (id),
    destination text NOT NULL CHECK (destination ~ '^[A-Z]{2}$'),
    type_code text NOT NULL,
    status text NOT NULL CHECK (status IN ('requested', 'payment-required', 'applying', 'issued', 'refused', 'used-up', 'expired')),
    number text NULL,
    quote_json text NULL,
    checkout_url text NULL,
    evisa_reference text NULL,
    entries_allowed integer NULL,
    entries_used integer NOT NULL,
    stay_days integer NOT NULL,
    valid_until timestamptz NULL,
    reason text NULL,
    created_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL
);
CREATE INDEX ix_traveller_entry_right_owner ON traveller_entry_right (traveller_id, draft_id);
