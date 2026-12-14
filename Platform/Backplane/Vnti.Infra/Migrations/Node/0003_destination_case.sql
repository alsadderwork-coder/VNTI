-- 0003 destination case management: products, applications, payments, workflow, findings,
-- decisions, authorisations and verifiers. Country-owned tables pin country_code to this node.

CREATE TABLE product_version (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    country_code text NOT NULL CHECK (country_code = '{{country_code}}'),
    product_code text NOT NULL,
    version_number integer NOT NULL,
    name text NOT NULL,
    status text NOT NULL,
    definition_json text NOT NULL,
    created_by text NOT NULL,
    created_at timestamptz NOT NULL,
    published_by text NULL,
    published_at timestamptz NULL,
    UNIQUE (product_code, version_number)
);

-- A published definition is immutable (FR-CAT, ADR-007): only status may change afterwards.
CREATE FUNCTION vnti_protect_published_product() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    IF OLD.status <> 'Draft' AND (NEW.definition_json IS DISTINCT FROM OLD.definition_json OR NEW.name IS DISTINCT FROM OLD.name) THEN
        RAISE EXCEPTION 'published product versions are immutable' USING ERRCODE = 'insufficient_privilege';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER product_version_immutable BEFORE UPDATE ON product_version
FOR EACH ROW EXECUTE FUNCTION vnti_protect_published_product();

CREATE TABLE destination_application (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    country_code text NOT NULL CHECK (country_code = '{{country_code}}'),
    application_number text NOT NULL UNIQUE,
    subject_id text NOT NULL,
    hub_draft_id uuid NOT NULL UNIQUE,
    submission_id uuid NOT NULL,
    product_version_id uuid NOT NULL REFERENCES product_version (id),
    product_code text NOT NULL,
    product_version_number integer NOT NULL,
    expedited boolean NOT NULL,
    status text NOT NULL,
    package_protected text NOT NULL,
    document_number_lookup text NOT NULL,
    applicant_name_protected text NOT NULL,
    nationality text NOT NULL,
    received_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL,
    decided_at timestamptz NULL
);
CREATE INDEX ix_application_status ON destination_application (status, received_at);
CREATE INDEX ix_application_subject ON destination_application (subject_id);

CREATE TABLE application_event (
    id uuid PRIMARY KEY,
    application_id uuid NOT NULL REFERENCES destination_application (id),
    from_status text NULL,
    to_status text NOT NULL,
    actor text NOT NULL,
    reason text NULL,
    occurred_at timestamptz NOT NULL
);
CREATE INDEX ix_application_event_app ON application_event (application_id);

CREATE TABLE decision (
    id uuid PRIMARY KEY,
    application_id uuid NOT NULL UNIQUE REFERENCES destination_application (id),
    outcome text NOT NULL,
    automated boolean NOT NULL,
    decided_by text NOT NULL,
    reason_code text NOT NULL,
    reason_text text NULL,
    product_version_number integer NOT NULL,
    decided_at timestamptz NOT NULL,
    -- Automated decisions may grant but never refuse (SRS 9.2).
    CHECK (NOT (automated AND outcome = 'Refuse'))
);

CREATE TABLE information_request (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    application_id uuid NOT NULL REFERENCES destination_application (id),
    question text NOT NULL,
    requested_by text NOT NULL,
    requested_at timestamptz NOT NULL,
    respond_by timestamptz NOT NULL,
    status text NOT NULL,
    response text NULL,
    responded_at timestamptz NULL
);

CREATE TABLE payment_order (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    application_id uuid NOT NULL UNIQUE REFERENCES destination_application (id),
    amount numeric(18,4) NOT NULL,
    currency text NOT NULL,
    quote_json text NOT NULL,
    status text NOT NULL,
    provider_checkout_id text NULL UNIQUE,
    checkout_url text NULL,
    created_at timestamptz NOT NULL,
    completed_at timestamptz NULL
);

CREATE TABLE payment_event (
    id text PRIMARY KEY,
    payment_order_id uuid NOT NULL REFERENCES payment_order (id),
    event_type text NOT NULL,
    payload_json text NOT NULL,
    received_at timestamptz NOT NULL
);

CREATE TABLE workflow_instance (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    application_id uuid NOT NULL UNIQUE REFERENCES destination_application (id),
    product_version_id uuid NOT NULL REFERENCES product_version (id),
    current_step_id text NOT NULL,
    status text NOT NULL,
    started_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL
);

CREATE TABLE workflow_step_log (
    id uuid PRIMARY KEY,
    instance_id uuid NOT NULL REFERENCES workflow_instance (id),
    step_id text NOT NULL,
    step_type text NOT NULL,
    outcome text NOT NULL,
    detail text NULL,
    occurred_at timestamptz NOT NULL
);
CREATE INDEX ix_workflow_step_log_instance ON workflow_step_log (instance_id);

CREATE TABLE review_task (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    application_id uuid NOT NULL REFERENCES destination_application (id),
    instance_id uuid NOT NULL REFERENCES workflow_instance (id),
    step_id text NOT NULL,
    required_role text NOT NULL,
    status text NOT NULL,
    claimed_by text NULL,
    created_at timestamptz NOT NULL,
    completed_at timestamptz NULL
);
CREATE INDEX ix_review_task_open ON review_task (status, created_at);

CREATE TABLE external_check (
    id uuid PRIMARY KEY,
    application_id uuid NOT NULL REFERENCES destination_application (id),
    check_kind text NOT NULL,
    status text NOT NULL,
    provider text NOT NULL,
    provider_reference text NULL,
    result_code text NOT NULL,
    detail text NULL,
    completed_at timestamptz NOT NULL
);
CREATE INDEX ix_external_check_app ON external_check (application_id);

CREATE TABLE assessment_finding (
    id uuid PRIMARY KEY,
    application_id uuid NOT NULL REFERENCES destination_application (id),
    round integer NOT NULL,
    dimension text NOT NULL,
    rule_id text NOT NULL,
    outcome text NOT NULL,
    explanation text NOT NULL,
    evidence_ref text NULL,
    product_version_number integer NOT NULL,
    created_at timestamptz NOT NULL
);
CREATE INDEX ix_assessment_finding_app ON assessment_finding (application_id, round);

CREATE TABLE authorisation (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    country_code text NOT NULL CHECK (country_code = '{{country_code}}'),
    application_id uuid NOT NULL UNIQUE REFERENCES destination_application (id),
    authorisation_number text NOT NULL UNIQUE,
    subject_id text NOT NULL,
    product_code text NOT NULL,
    document_number_lookup text NOT NULL,
    document_issuing_country text NOT NULL,
    valid_from timestamptz NOT NULL,
    valid_until timestamptz NOT NULL,
    status text NOT NULL,
    credential_jws text NOT NULL,
    issued_at timestamptz NOT NULL
);
CREATE INDEX ix_authorisation_document ON authorisation (document_issuing_country, document_number_lookup);
CREATE INDEX ix_authorisation_subject ON authorisation (subject_id);

CREATE TABLE authorisation_status_event (
    id uuid PRIMARY KEY,
    authorisation_id uuid NOT NULL REFERENCES authorisation (id),
    status text NOT NULL,
    actor text NOT NULL,
    reason text NULL,
    occurred_at timestamptz NOT NULL
);

CREATE TABLE verifier (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    client_id text NOT NULL UNIQUE,
    name text NOT NULL,
    claim_set text NOT NULL,
    public_jwk text NOT NULL,
    active boolean NOT NULL,
    created_at timestamptz NOT NULL
);

DO $$
DECLARE t text;
BEGIN
    FOREACH t IN ARRAY ARRAY['application_event', 'decision', 'workflow_step_log', 'external_check', 'assessment_finding', 'authorisation_status_event', 'payment_event']
    LOOP
        EXECUTE format('CREATE TRIGGER %I BEFORE UPDATE OR DELETE ON %I FOR EACH ROW EXECUTE FUNCTION vnti_reject_modification()', t || '_append_only', t);
    END LOOP;
END;
$$;
