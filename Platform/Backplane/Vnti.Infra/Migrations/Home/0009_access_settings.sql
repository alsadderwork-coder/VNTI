-- ADR-039: editable staff roles, per-person permission exceptions and versioned portal settings.
CREATE TABLE staff_role (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    code text NOT NULL UNIQUE CHECK (code ~ '^[a-z][a-z0-9-]{1,39}$'),
    name text NOT NULL CHECK (length(name) BETWEEN 1 AND 80),
    name_ar text NULL,
    description text NULL,
    permissions_json text NOT NULL,
    built_in boolean NOT NULL,
    active boolean NOT NULL,
    updated_by text NOT NULL,
    updated_at timestamptz NOT NULL
);

CREATE TABLE permission_override (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    account_id uuid NOT NULL REFERENCES user_account (id),
    permission text NOT NULL,
    is_grant boolean NOT NULL,
    starts_at timestamptz NOT NULL,
    ends_at timestamptz NULL,
    reason text NOT NULL CHECK (length(reason) BETWEEN 3 AND 500),
    created_by text NOT NULL,
    created_at timestamptz NOT NULL,
    revoked_by text NULL,
    revoked_at timestamptz NULL,
    CHECK (ends_at IS NULL OR ends_at > starts_at),
    CHECK (created_by <> account_id::text)
);
CREATE INDEX ix_permission_override_account ON permission_override (account_id) WHERE revoked_at IS NULL;

CREATE TABLE country_settings_version (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    version_number integer NOT NULL UNIQUE,
    name text NOT NULL,
    description text NULL,
    status text NOT NULL CHECK (status IN ('Draft', 'AwaitingActivation', 'Active', 'Inactive')),
    body_json text NOT NULL,
    created_by text NOT NULL,
    created_at timestamptz NOT NULL,
    submitted_by text NULL,
    submitted_at timestamptz NULL,
    activated_by text NULL,
    activated_at timestamptz NULL,
    CHECK (status <> 'Active' OR (activated_by IS NOT NULL AND activated_by <> submitted_by))
);
CREATE UNIQUE INDEX ux_country_settings_active ON country_settings_version (status) WHERE status = 'Active';

-- A submitted or active settings version does not change; only its status may.
CREATE FUNCTION vnti_protect_settings_version() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    IF OLD.status <> 'Draft' AND (NEW.body_json IS DISTINCT FROM OLD.body_json OR NEW.name IS DISTINCT FROM OLD.name) THEN
        RAISE EXCEPTION 'submitted settings versions are immutable' USING ERRCODE = 'insufficient_privilege';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER country_settings_version_immutable BEFORE UPDATE ON country_settings_version
FOR EACH ROW EXECUTE FUNCTION vnti_protect_settings_version();
