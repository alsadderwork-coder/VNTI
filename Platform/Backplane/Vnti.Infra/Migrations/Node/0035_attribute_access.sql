-- ADR-055: attribute rules on a staff account (after AMAN's user contexts): extra roles, networks, access period and the
-- highest risk level of case the person may grant. One row per account at most; its id is the account's id.
CREATE TABLE account_access (
    id uuid PRIMARY KEY REFERENCES user_account (id),
    version integer NOT NULL,
    extra_roles_json text NOT NULL DEFAULT '[]',
    networks_json text NOT NULL DEFAULT '[]',
    access_from timestamptz NULL,
    access_until timestamptz NULL,
    max_grant_risk text NULL CHECK (max_grant_risk IN ('low', 'medium', 'high', 'critical')),
    updated_by text NOT NULL,
    updated_at timestamptz NOT NULL,
    CHECK (access_until IS NULL OR access_from IS NULL OR access_until > access_from),
    CHECK (updated_by <> id::text)
);

-- ADR-055: an outside system may hold roles as well as single permissions, and may be limited to a period.
ALTER TABLE integration_client ADD COLUMN roles_json text NOT NULL DEFAULT '[]';
ALTER TABLE integration_client ADD COLUMN access_from timestamptz NULL;
ALTER TABLE integration_client ADD COLUMN access_until timestamptz NULL;
ALTER TABLE integration_client ADD CONSTRAINT integration_client_access_window_check CHECK (access_until IS NULL OR access_from IS NULL OR access_until > access_from);
