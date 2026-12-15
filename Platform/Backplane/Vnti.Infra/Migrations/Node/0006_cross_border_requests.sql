-- Cross-country data requests (FR-FED-003..006). Outgoing rows belong to this node's applications;
-- incoming rows are other countries' requests about this node's subjects, decided here.
CREATE TABLE cross_border_request (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    country_code text NOT NULL CHECK (country_code = '{{country_code}}'),
    request_id uuid NOT NULL,
    direction text NOT NULL CHECK (direction IN ('Outgoing', 'Incoming')),
    counterpart_country text NOT NULL CHECK (counterpart_country ~ '^[A-Z]{2}$' AND counterpart_country <> '{{country_code}}'),
    application_id uuid NULL REFERENCES destination_application (id),
    application_number text NOT NULL,
    subject_id text NOT NULL,
    purpose text NOT NULL,
    legal_basis text NOT NULL,
    scope text NOT NULL,
    requested_by text NOT NULL,
    requested_at timestamptz NOT NULL,
    status text NOT NULL CHECK (status IN ('Pending', 'Released', 'Refused', 'Undeliverable', 'InvalidResponse')),
    released_scope text NULL,
    decided_by text NULL,
    decision_note text NULL,
    decided_at timestamptz NULL,
    attestation text NULL,
    created_at timestamptz NOT NULL,
    CHECK ((direction = 'Outgoing') = (application_id IS NOT NULL))
);
CREATE UNIQUE INDEX ux_cross_border_request ON cross_border_request (request_id, direction);
CREATE INDEX ix_cross_border_request_application ON cross_border_request (application_id) WHERE application_id IS NOT NULL;
CREATE INDEX ix_cross_border_request_pending ON cross_border_request (direction, status, requested_at);
