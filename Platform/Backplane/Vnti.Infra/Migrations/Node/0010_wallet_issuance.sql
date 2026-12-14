-- ADR-026: OpenID4VCI 1.0 pre-authorised issuance of SD-JWT VC credentials and the Token Status List.
CREATE SEQUENCE authorisation_status_index_seq AS integer MINVALUE 0 START WITH 0;
ALTER TABLE authorisation ADD COLUMN status_list_index integer NULL UNIQUE;
ALTER TABLE authorisation ADD COLUMN document_number_protected text NULL;

CREATE TABLE wallet_offer (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    authorisation_id uuid NOT NULL REFERENCES authorisation (id),
    code_hash text NOT NULL UNIQUE,
    created_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL,
    redeemed_at timestamptz NULL,
    access_token_hash text NULL UNIQUE,
    access_token_expires_at timestamptz NULL,
    credential_issued_at timestamptz NULL,
    holder_key_thumbprint text NULL,
    withdrawn_at timestamptz NULL,
    CHECK (access_token_hash IS NULL OR redeemed_at IS NOT NULL)
);
CREATE INDEX ix_wallet_offer_authorisation ON wallet_offer (authorisation_id);

CREATE TABLE wallet_nonce (
    id uuid PRIMARY KEY,
    nonce_hash text NOT NULL UNIQUE,
    expires_at timestamptz NOT NULL,
    used_at timestamptz NULL
);
CREATE INDEX ix_wallet_nonce_expiry ON wallet_nonce (expires_at);
