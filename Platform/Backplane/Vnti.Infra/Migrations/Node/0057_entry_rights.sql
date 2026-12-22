-- ADR-074: entry rights sold at trip time to nationalities that need a visa; the visa is issued by the country's own
-- eVisa system and only its reference is kept. A payment order buys either an application fee or one entry right.
CREATE TABLE entry_right (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    application_id uuid NOT NULL REFERENCES destination_application (id),
    home_draft_id uuid NOT NULL,
    home_deployment text NOT NULL,
    number text NOT NULL UNIQUE,
    type_code text NOT NULL CHECK (type_code ~ '^[a-z][a-z0-9-]{0,39}$'),
    nationality text NOT NULL CHECK (nationality ~ '^[A-Z]{3}$'),
    amount numeric(18, 2) NOT NULL CHECK (amount >= 0),
    currency text NOT NULL CHECK (currency ~ '^[A-Z]{3}$'),
    status text NOT NULL CHECK (status IN ('payment-required', 'applying', 'issued', 'refused', 'used-up', 'expired')),
    order_id uuid NULL REFERENCES payment_order (id),
    checkout_url text NULL,
    evisa_reference text NULL,
    entries_allowed integer NULL CHECK (entries_allowed IS NULL OR entries_allowed > 0),
    entries_used integer NOT NULL CHECK (entries_used >= 0),
    stay_days integer NOT NULL CHECK (stay_days BETWEEN 1 AND 365),
    issued_at timestamptz NULL,
    valid_until timestamptz NULL,
    attempts integer NOT NULL,
    next_attempt_at timestamptz NULL,
    last_error text NULL,
    created_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL
);
CREATE INDEX ix_entry_right_application ON entry_right (application_id, status);
CREATE INDEX ix_entry_right_due ON entry_right (next_attempt_at) WHERE status = 'applying';

ALTER TABLE payment_order ADD COLUMN entry_right_id uuid NULL;

-- One application fee order per application still; entry right orders are extra (one per entry right).
ALTER TABLE payment_order DROP CONSTRAINT payment_order_application_id_key;
CREATE UNIQUE INDEX ux_payment_order_application_fee ON payment_order (application_id) WHERE entry_right_id IS NULL;
CREATE UNIQUE INDEX ux_payment_order_entry_right ON payment_order (entry_right_id) WHERE entry_right_id IS NOT NULL;
