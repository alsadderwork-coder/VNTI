-- ADR-047: an integration client is an outside system or a member country, and needs a TOTP code for each token.
-- Clients from before this change keep working nowhere until an administrator creates their TOTP key.
ALTER TABLE integration_client
    ADD COLUMN member_country text NULL CHECK (member_country ~ '^[A-Z]{2}$' AND member_country <> '{{country_code}}'),
    ADD COLUMN totp_key_protected text NULL,
    ADD COLUMN totp_last_step bigint NULL,
    ADD COLUMN totp_rotated_at timestamptz NULL,
    ADD COLUMN revision integer NOT NULL DEFAULT 1,
    ADD COLUMN changed_by text NULL;

-- Approval is by somebody other than whoever last changed the grant. Until now only the creator was excluded, so a second
-- administrator could widen a client and approve that change alone.
UPDATE integration_client SET changed_by = created_by;
ALTER TABLE integration_client
    ALTER COLUMN changed_by SET NOT NULL,
    DROP CONSTRAINT integration_client_check,
    ADD CONSTRAINT integration_client_approved_by_another CHECK (status <> 'Active' OR (approved_by IS NOT NULL AND approved_by <> changed_by));

-- One grant per member country.
CREATE UNIQUE INDEX ux_integration_client_member ON integration_client (member_country) WHERE member_country IS NOT NULL;

-- The credentials other member countries gave this one, and the token each currently buys. All secrets are encrypted.
CREATE TABLE partner_credential (
    id text PRIMARY KEY CHECK (id ~ '^[A-Z]{2}$' AND id <> '{{country_code}}'),
    version integer NOT NULL,
    client_id text NOT NULL,
    secret_protected text NOT NULL,
    totp_key_protected text NOT NULL,
    saved_by text NOT NULL,
    saved_at timestamptz NOT NULL,
    token_protected text NULL,
    token_expires_at timestamptz NULL,
    totp_last_step bigint NULL,
    last_token_at timestamptz NULL,
    last_problem text NULL,
    last_problem_at timestamptz NULL,
    failures integer NOT NULL DEFAULT 0,
    retry_at timestamptz NULL
);
