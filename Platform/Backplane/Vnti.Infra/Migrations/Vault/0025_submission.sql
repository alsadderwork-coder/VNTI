-- ADR-049: one submission to several countries, who approves first, how it is paid, and its two statuses.
CREATE TABLE submission (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    traveller_id uuid NOT NULL REFERENCES traveller (id),
    first_approval text NOT NULL CHECK (first_approval IN ('Home', 'Primary')),
    first_approver text NOT NULL CHECK (first_approver ~ '^[A-Z]{2}$'),
    first_approval_draft_id uuid NULL,
    payment_mode text NOT NULL CHECK (payment_mode IN ('perCountry', 'single')),
    internal_status text NOT NULL,
    external_status text NOT NULL,
    completed_at timestamptz NULL,
    card_released_at timestamptz NULL,
    created_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL
);
CREATE INDEX ix_submission_traveller ON submission (traveller_id);

ALTER TABLE destination_draft ADD COLUMN role text NOT NULL DEFAULT 'Destination' CHECK (role IN ('Destination', 'HomeApproval', 'Primary'));
ALTER TABLE destination_draft ADD COLUMN card_requested boolean NOT NULL DEFAULT false;
ALTER TABLE destination_draft ADD COLUMN prepaid_json text NULL;
CREATE INDEX ix_destination_draft_submission ON destination_draft (submission_id);

-- ADR-049 decision 3: one upload may serve every chosen country that asks for the same document ('*' until submitted).
ALTER TABLE traveller_attachment DROP CONSTRAINT traveller_attachment_destination_check;
ALTER TABLE traveller_attachment ADD CONSTRAINT traveller_attachment_destination_check CHECK (destination ~ '^[A-Z]{2}$' OR destination = '*');
