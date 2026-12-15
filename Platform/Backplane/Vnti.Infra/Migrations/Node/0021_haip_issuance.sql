-- ADR-027: HAIP issuance. DPoP-bound access tokens from either grant, transaction codes and issuer_state on
-- offers, and the authorisation code flow (PAR, PKCE, sign-in at the Hub). Tokens in flight (10 minutes) are dropped.
ALTER TABLE wallet_offer DROP CONSTRAINT IF EXISTS wallet_offer_check;
ALTER TABLE wallet_offer DROP COLUMN access_token_hash;
ALTER TABLE wallet_offer DROP COLUMN access_token_expires_at;
ALTER TABLE wallet_offer DROP COLUMN holder_key_thumbprint;
ALTER TABLE wallet_offer ADD COLUMN tx_code_hash text NULL;
ALTER TABLE wallet_offer ADD COLUMN tx_code_attempts integer NOT NULL DEFAULT 0;
ALTER TABLE wallet_offer ADD COLUMN issuer_state_hash text NULL UNIQUE;

CREATE TABLE wallet_authorization (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    request_uri_hash text NOT NULL UNIQUE,
    client_id text NOT NULL,
    redirect_uri text NOT NULL,
    code_challenge text NOT NULL,
    state text NULL,
    offer_id uuid NULL REFERENCES wallet_offer (id),
    dpop_thumbprint text NULL,
    wallet_key_storage text NULL,
    created_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL,
    hub_state_hash text NULL UNIQUE,
    subject_id text NULL,
    authorisation_id uuid NULL REFERENCES authorisation (id),
    code_hash text NULL UNIQUE,
    code_expires_at timestamptz NULL,
    redeemed_at timestamptz NULL
);
CREATE INDEX ix_wallet_authorization_expiry ON wallet_authorization (expires_at);

CREATE TABLE wallet_access_token (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    token_hash text NOT NULL UNIQUE,
    authorisation_id uuid NOT NULL REFERENCES authorisation (id),
    offer_id uuid NULL REFERENCES wallet_offer (id),
    client_id text NULL,
    dpop_thumbprint text NOT NULL,
    expires_at timestamptz NOT NULL,
    credential_issued_at timestamptz NULL,
    holder_key_thumbprint text NULL,
    holder_key_storage text NULL
);
CREATE INDEX ix_wallet_access_token_authorisation ON wallet_access_token (authorisation_id);
