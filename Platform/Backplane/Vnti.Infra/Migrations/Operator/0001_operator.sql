-- 0001 operator store (ADR-073): audit chain, operator staff accounts, payment ledger, settlement statements, shared content.
-- No traveller data: country, application number, amounts, fee lines and provider references only.

CREATE TABLE audit_chain_head (
    id integer PRIMARY KEY CHECK (id = 1),
    last_sequence bigint NOT NULL,
    last_hash text NOT NULL
);

INSERT INTO audit_chain_head (id, last_sequence, last_hash)
VALUES (1, 0, '0000000000000000000000000000000000000000000000000000000000000000');

CREATE TABLE audit_event (
    id uuid PRIMARY KEY,
    sequence bigint NOT NULL UNIQUE CHECK (sequence > 0),
    occurred_at timestamptz NOT NULL,
    country_code text NULL CHECK (country_code IS NULL OR country_code ~ '^[A-Z]{2}$'),
    actor_id text NOT NULL,
    actor_role text NULL,
    action text NOT NULL,
    target_type text NULL,
    target_id text NULL,
    outcome text NOT NULL,
    reason text NULL,
    purpose text NULL,
    correlation_id text NULL,
    previous_hash text NOT NULL,
    hash text NOT NULL
);

CREATE FUNCTION vnti_reject_modification() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'table % is append-only', TG_TABLE_NAME USING ERRCODE = 'insufficient_privilege';
END;
$$;

CREATE TRIGGER audit_event_append_only
BEFORE UPDATE OR DELETE ON audit_event
FOR EACH ROW EXECUTE FUNCTION vnti_reject_modification();

CREATE TRIGGER audit_event_no_truncate
BEFORE TRUNCATE ON audit_event
FOR EACH STATEMENT EXECUTE FUNCTION vnti_reject_modification();

CREATE TABLE user_account (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    kind text NOT NULL,
    email text NOT NULL UNIQUE,
    password_hash text NOT NULL,
    country_code text NULL,
    role text NOT NULL,
    display_name text NOT NULL,
    email_verified_at timestamptz NULL,
    email_verification_code_hash text NULL,
    failed_sign_ins integer NOT NULL,
    locked_until timestamptz NULL,
    second_factor text NULL,
    active boolean NOT NULL,
    created_at timestamptz NOT NULL
);

CREATE TABLE refresh_token (
    id uuid PRIMARY KEY,
    account_id uuid NOT NULL REFERENCES user_account (id),
    family_id uuid NOT NULL,
    token_hash text NOT NULL UNIQUE,
    issued_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL,
    used_at timestamptz NULL,
    revoked_at timestamptz NULL
);
CREATE INDEX ix_refresh_token_family ON refresh_token (family_id);
ALTER TABLE user_account ADD COLUMN password_reset_hash text;

CREATE TABLE operator_payment (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    country_code text NOT NULL CHECK (country_code ~ '^[A-Z]{2}$'),
    application_number text NULL,
    description text NOT NULL,
    amount numeric(18,4) NOT NULL CHECK (amount > 0),
    currency text NOT NULL CHECK (currency ~ '^[A-Z]{3}$'),
    lines_json text NOT NULL,
    status text NOT NULL CHECK (status IN ('open', 'paid', 'failed', 'refunded', 'partially-refunded', 'disputed', 'charged-back')),
    refunded numeric(18,4) NOT NULL,
    checkout_id text NOT NULL UNIQUE,
    checkout_url text NOT NULL,
    node_webhook_url text NOT NULL,
    created_at timestamptz NOT NULL,
    paid_at timestamptz NULL,
    updated_at timestamptz NOT NULL
);
CREATE INDEX ix_operator_payment_country ON operator_payment (country_code, created_at);

CREATE TABLE operator_payment_event (
    id text PRIMARY KEY,
    payment_id uuid NOT NULL REFERENCES operator_payment (id),
    type text NOT NULL,
    body text NOT NULL,
    received_at timestamptz NOT NULL,
    forward_status integer NOT NULL,
    forwarded_at timestamptz NULL
);

CREATE TABLE operator_statement (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    country_code text NOT NULL CHECK (country_code ~ '^[A-Z]{2}$'),
    currency text NOT NULL,
    period_from timestamptz NOT NULL,
    period_to timestamptz NOT NULL,
    government_net numeric(18,4) NOT NULL,
    platform_net numeric(18,4) NOT NULL,
    tax_included numeric(18,4) NOT NULL,
    entries integer NOT NULL,
    body_json text NOT NULL,
    digest text NOT NULL,
    status text NOT NULL CHECK (status IN ('prepared', 'settled')),
    prepared_by text NOT NULL,
    prepared_at timestamptz NOT NULL,
    transfer_reference text NULL,
    transferred_on date NULL,
    transfer_amount numeric(18,4) NULL,
    recorded_by text NULL,
    recorded_at timestamptz NULL
);
CREATE INDEX ix_operator_statement_country ON operator_statement (country_code, prepared_at);

CREATE TABLE operator_ledger_entry (
    id uuid PRIMARY KEY,
    payment_id uuid NOT NULL REFERENCES operator_payment (id),
    country_code text NOT NULL CHECK (country_code ~ '^[A-Z]{2}$'),
    kind text NOT NULL CHECK (kind IN ('collected', 'refunded', 'charged-back')),
    line_code text NOT NULL,
    recipient text NOT NULL CHECK (recipient IN ('government', 'platform')),
    account_code text NULL,
    amount numeric(18,4) NOT NULL,
    tax_amount numeric(18,4) NOT NULL,
    currency text NOT NULL,
    reference text NOT NULL,
    occurred_at timestamptz NOT NULL,
    statement_id uuid NULL REFERENCES operator_statement (id)
);
CREATE INDEX ix_operator_ledger_open ON operator_ledger_entry (country_code, currency) WHERE statement_id IS NULL;

CREATE TABLE shared_content_version (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    version_number integer NOT NULL UNIQUE CHECK (version_number > 0),
    status text NOT NULL CHECK (status IN ('draft', 'published', 'superseded')),
    body_json text NOT NULL,
    change_note text NULL,
    created_by text NOT NULL,
    created_at timestamptz NOT NULL,
    updated_by text NULL,
    updated_at timestamptz NULL,
    published_by text NULL,
    published_at timestamptz NULL,
    signed_bundle text NULL
);
CREATE UNIQUE INDEX ux_shared_content_one_draft ON shared_content_version (status) WHERE status = 'draft';
CREATE UNIQUE INDEX ux_shared_content_one_published ON shared_content_version (status) WHERE status = 'published';
