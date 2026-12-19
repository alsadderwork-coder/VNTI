-- OP item 28: the country's activity catalogue (after AMAN's activities), versioned with dual control.
CREATE TABLE workflow_activity_definition (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    country_code text NOT NULL CHECK (country_code = '{{country_code}}'),
    code text NOT NULL CHECK (code ~ '^[A-Z][A-Z0-9_]{1,39}$'),
    version_number integer NOT NULL,
    category text NOT NULL CHECK (category IN ('http', 'notification', 'document', 'additionalInformation')),
    status text NOT NULL CHECK (status IN ('Draft', 'AwaitingApproval', 'Published', 'Retired')),
    body_json text NOT NULL,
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

CREATE FUNCTION vnti_protect_published_activity() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    IF OLD.status <> 'Draft' AND (NEW.body_json IS DISTINCT FROM OLD.body_json OR NEW.category IS DISTINCT FROM OLD.category) THEN
        RAISE EXCEPTION 'submitted catalogue activities are immutable' USING ERRCODE = 'insufficient_privilege';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER workflow_activity_definition_immutable BEFORE UPDATE ON workflow_activity_definition
FOR EACH ROW EXECUTE FUNCTION vnti_protect_published_activity();
