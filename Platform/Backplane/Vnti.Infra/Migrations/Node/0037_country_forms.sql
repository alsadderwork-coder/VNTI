-- ADR-059: the country's forms library (as AMAN's Form). A service names forms by code per applicant nationality;
-- a service version copies the layout in when it is submitted, so this table never changes a published version.
CREATE TABLE country_form (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    country_code text NOT NULL CHECK (country_code = '{{country_code}}'),
    code text NOT NULL UNIQUE CHECK (code ~ '^[A-Z][A-Z0-9-]{1,39}$'),
    name_json text NOT NULL,
    description text NULL,
    layout_json text NOT NULL,
    created_by text NOT NULL,
    created_at timestamptz NOT NULL,
    updated_by text NOT NULL,
    updated_at timestamptz NOT NULL
);
