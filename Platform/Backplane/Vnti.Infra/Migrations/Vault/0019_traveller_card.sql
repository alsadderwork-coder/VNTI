-- ADR-035: the home-issued pre-clearance card (wallet and physical) and its print orders.
CREATE TABLE traveller_card (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    traveller_id uuid NOT NULL REFERENCES traveller (id),
    document_id uuid NOT NULL REFERENCES travel_document (id),
    home_country text NOT NULL CHECK (home_country ~ '^[A-Z]{2}$'),
    card_number text NOT NULL UNIQUE,
    card_version integer NOT NULL CHECK (card_version >= 1),
    status text NOT NULL CHECK (status IN ('Active', 'Superseded', 'Cancelled')),
    issued_at timestamptz NOT NULL,
    valid_until timestamptz NOT NULL CHECK (valid_until > issued_at)
);
CREATE UNIQUE INDEX ux_traveller_card_active ON traveller_card (traveller_id) WHERE status = 'Active';

CREATE TABLE card_print_order (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    card_id uuid NOT NULL REFERENCES traveller_card (id),
    traveller_id uuid NOT NULL REFERENCES traveller (id),
    card_version integer NOT NULL,
    reason text NOT NULL CHECK (reason IN ('first-issue', 'reprint')),
    content_json text NOT NULL,
    status text NOT NULL CHECK (status IN ('Requested', 'Submitted', 'Printed', 'Dispatched', 'Delivered', 'Failed')),
    provider_reference text NULL,
    detail text NULL,
    requested_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL,
    UNIQUE (card_id, card_version)
);
CREATE INDEX ix_card_print_order_open ON card_print_order (status) WHERE status IN ('Requested', 'Submitted', 'Printed', 'Dispatched');
