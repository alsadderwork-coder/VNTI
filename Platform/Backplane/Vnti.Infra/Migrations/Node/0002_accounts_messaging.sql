-- 0002 accounts and messaging (ADR-020 login, ADR-011 outbox and inbox).

CREATE TABLE user_account (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    kind text NOT NULL,
    email text NOT NULL UNIQUE,
    password_hash text NOT NULL,
    country_code text NULL CHECK (country_code IS NULL OR country_code = '{{country_code}}'),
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

CREATE TABLE outbox_message (
    id uuid PRIMARY KEY,
    recipient text NOT NULL,
    message_type text NOT NULL,
    purpose text NOT NULL,
    correlation_id text NOT NULL,
    payload_json text NOT NULL,
    created_at timestamptz NOT NULL,
    next_attempt_at timestamptz NOT NULL,
    dispatched_at timestamptz NULL,
    attempts integer NOT NULL,
    last_error text NULL
);
CREATE INDEX ix_outbox_pending ON outbox_message (next_attempt_at) WHERE dispatched_at IS NULL;

CREATE TABLE inbox_message (
    id text PRIMARY KEY,
    message_type text NOT NULL,
    received_at timestamptz NOT NULL
);
