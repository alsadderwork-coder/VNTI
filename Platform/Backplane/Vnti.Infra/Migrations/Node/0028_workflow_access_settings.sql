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

-- ADR-039: systems that call this node's API on their own, limited to listed networks.
CREATE TABLE integration_client (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    client_id text NOT NULL UNIQUE,
    name text NOT NULL CHECK (length(name) BETWEEN 1 AND 100),
    description text NULL,
    secret_hash text NOT NULL,
    scopes_json text NOT NULL,
    networks_json text NOT NULL,
    status text NOT NULL CHECK (status IN ('Pending', 'Active', 'Suspended')),
    created_by text NOT NULL,
    created_at timestamptz NOT NULL,
    approved_by text NULL,
    approved_at timestamptz NULL,
    secret_rotated_at timestamptz NULL,
    last_used_at timestamptz NULL,
    last_used_from text NULL,
    CHECK (status = 'Pending' OR (approved_by IS NOT NULL AND approved_by <> created_by))
);

-- ADR-038: reusable workflow blocks, product change notes, the designed form of a version, run facts, task due times.
CREATE TABLE workflow_block (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    country_code text NOT NULL CHECK (country_code = '{{country_code}}'),
    code text NOT NULL CHECK (code ~ '^[a-z][a-z0-9-]{1,39}$'),
    version_number integer NOT NULL,
    name text NOT NULL,
    description text NULL,
    status text NOT NULL CHECK (status IN ('Draft', 'AwaitingApproval', 'Published', 'Retired')),
    steps_json text NOT NULL,
    change_note text NULL,
    created_by text NOT NULL,
    created_at timestamptz NOT NULL,
    submitted_by text NULL,
    submitted_at timestamptz NULL,
    published_by text NULL,
    published_at timestamptz NULL,
    UNIQUE (code, version_number),
    CHECK (status NOT IN ('Published', 'Retired') OR (published_by IS NOT NULL AND published_by <> submitted_by))
);

CREATE FUNCTION vnti_protect_published_block() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    IF OLD.status <> 'Draft' AND (NEW.steps_json IS DISTINCT FROM OLD.steps_json OR NEW.name IS DISTINCT FROM OLD.name) THEN
        RAISE EXCEPTION 'submitted workflow blocks are immutable' USING ERRCODE = 'insufficient_privilege';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER workflow_block_immutable BEFORE UPDATE ON workflow_block
FOR EACH ROW EXECUTE FUNCTION vnti_protect_published_block();

ALTER TABLE product_version ADD COLUMN change_note text NULL;
ALTER TABLE product_version ADD COLUMN design_json text NULL;

CREATE OR REPLACE FUNCTION vnti_protect_published_product() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    IF OLD.status <> 'Draft' AND (NEW.definition_json IS DISTINCT FROM OLD.definition_json OR NEW.name IS DISTINCT FROM OLD.name
        OR NEW.change_note IS DISTINCT FROM OLD.change_note OR NEW.design_json IS DISTINCT FROM OLD.design_json) THEN
        RAISE EXCEPTION 'published product versions are immutable' USING ERRCODE = 'insufficient_privilege';
    END IF;
    RETURN NEW;
END;
$$;

ALTER TABLE workflow_instance ADD COLUMN facts_json text NULL;
ALTER TABLE review_task ADD COLUMN due_at timestamptz NULL;
CREATE INDEX ix_workflow_instance_status ON workflow_instance (status, updated_at DESC);
