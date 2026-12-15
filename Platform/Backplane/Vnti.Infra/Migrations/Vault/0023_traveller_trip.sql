-- ADR-041: trips the traveller declared (no mailbox or calendar access), with the destination's pre-travel answer.
CREATE TABLE traveller_trip (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    traveller_id uuid NOT NULL REFERENCES traveller (id),
    draft_id uuid NOT NULL REFERENCES destination_draft (id),
    destination text NOT NULL CHECK (destination ~ '^[A-Z]{2}$'),
    mode text NOT NULL CHECK (mode IN ('air', 'sea', 'land')),
    carrier text NULL,
    service_number text NULL,
    arrival_date date NOT NULL,
    booking_reference text NULL,
    status text NOT NULL CHECK (status IN ('Checking', 'Clear', 'ActionNeeded', 'Cancelled')),
    reasons text NULL,
    checked_at timestamptz NULL,
    created_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL
);

CREATE INDEX traveller_trip_owner ON traveller_trip (traveller_id, arrival_date);
