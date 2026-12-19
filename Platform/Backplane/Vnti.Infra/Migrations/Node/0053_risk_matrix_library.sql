-- ADR-069: several named risk matrices per country, versioned with dual control; the risk assessment step names one.
CREATE TABLE risk_matrix_definition (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    country_code text NOT NULL CHECK (country_code = '{{country_code}}'),
    code text NOT NULL CHECK (code ~ '^[A-Z][A-Z0-9-]{1,39}$'),
    version_number integer NOT NULL CHECK (version_number >= 1),
    status text NOT NULL CHECK (status IN ('Draft', 'AwaitingApproval', 'Published', 'Retired')),
    name_json text NOT NULL,
    description text NULL,
    matrix_json text NOT NULL,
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

CREATE FUNCTION vnti_protect_published_risk_matrix() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    IF OLD.status <> 'Draft' AND (NEW.matrix_json IS DISTINCT FROM OLD.matrix_json OR NEW.name_json IS DISTINCT FROM OLD.name_json) THEN
        RAISE EXCEPTION 'submitted risk matrices are immutable' USING ERRCODE = 'insufficient_privilege';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER risk_matrix_definition_immutable BEFORE UPDATE ON risk_matrix_definition
FOR EACH ROW EXECUTE FUNCTION vnti_protect_published_risk_matrix();

-- Which matrix produced the case's current level: DEFAULT, or CODE vN.
ALTER TABLE destination_application ADD COLUMN risk_matrix text NULL;

-- Seed files gain a part for their risk matrices, applied before the sample product.
ALTER TABLE seed_history DROP CONSTRAINT seed_history_part_check;
ALTER TABLE seed_history ADD CONSTRAINT seed_history_part_check CHECK (part IN ('sample', 'pack', 'risk'));
