-- 0003 traveller vault (SRS 7.1, 10.2). Personal fields are encrypted by the application;
-- *_lookup columns hold keyed HMACs for exact matching only.

CREATE TABLE traveller (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    account_id uuid NOT NULL UNIQUE REFERENCES user_account (id),
    status text NOT NULL,
    given_names_protected text NULL,
    surname_protected text NULL,
    date_of_birth_protected text NULL,
    nationality text NULL,
    created_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL
);

CREATE TABLE travel_document (
    id uuid PRIMARY KEY,
    traveller_id uuid NOT NULL REFERENCES traveller (id),
    document_type text NOT NULL,
    issuing_country text NOT NULL,
    number_protected text NOT NULL,
    number_lookup text NOT NULL,
    expires_on date NOT NULL,
    status text NOT NULL,
    chip_status text NOT NULL,
    superseded_by uuid NULL,
    added_at timestamptz NOT NULL
);
-- One passport, one profile (SRS v1.2): an active document number may belong to one traveller only.
CREATE UNIQUE INDEX ux_travel_document_active_number ON travel_document (issuing_country, number_lookup) WHERE status = 'Active';

CREATE TABLE evidence_record (
    id uuid PRIMARY KEY,
    traveller_id uuid NOT NULL REFERENCES traveller (id),
    document_id uuid NULL REFERENCES travel_document (id),
    kind text NOT NULL,
    outcome text NOT NULL,
    confidence numeric(18,4) NULL,
    provider text NOT NULL,
    provider_reference text NOT NULL,
    observed_at timestamptz NOT NULL,
    valid_until timestamptz NULL
);
CREATE INDEX ix_evidence_traveller ON evidence_record (traveller_id);

CREATE TRIGGER evidence_record_append_only
BEFORE UPDATE OR DELETE ON evidence_record
FOR EACH ROW EXECUTE FUNCTION vnti_reject_modification();

CREATE TABLE duplicate_review (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    traveller_id uuid NOT NULL REFERENCES traveller (id),
    candidate_traveller_id uuid NOT NULL REFERENCES traveller (id),
    score numeric(18,4) NOT NULL,
    status text NOT NULL,
    resolved_by text NULL,
    reason text NULL,
    created_at timestamptz NOT NULL,
    resolved_at timestamptz NULL
);

CREATE TABLE subject_mapping (
    id uuid PRIMARY KEY,
    traveller_id uuid NOT NULL REFERENCES traveller (id),
    destination text NOT NULL,
    subject_id text NOT NULL UNIQUE,
    UNIQUE (traveller_id, destination)
);

CREATE TABLE consent_record (
    id uuid PRIMARY KEY,
    traveller_id uuid NOT NULL REFERENCES traveller (id),
    destination text NOT NULL,
    draft_id uuid NOT NULL,
    purpose text NOT NULL,
    disclosed_fields text NOT NULL,
    granted_at timestamptz NOT NULL,
    withdrawn_at timestamptz NULL
);

CREATE TABLE destination_draft (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    submission_id uuid NOT NULL,
    traveller_id uuid NOT NULL REFERENCES traveller (id),
    document_id uuid NOT NULL REFERENCES travel_document (id),
    destination text NOT NULL,
    product_code text NOT NULL,
    product_version integer NOT NULL,
    expedited boolean NOT NULL,
    answers_json text NOT NULL,
    status text NOT NULL,
    application_number text NULL,
    next_action text NULL,
    quote_json text NULL,
    checkout_url text NULL,
    information_request text NULL,
    respond_by timestamptz NULL,
    credential_jws text NULL,
    valid_until timestamptz NULL,
    created_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL
);
CREATE INDEX ix_destination_draft_traveller ON destination_draft (traveller_id);
