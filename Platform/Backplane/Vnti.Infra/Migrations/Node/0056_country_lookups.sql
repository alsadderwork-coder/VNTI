-- ADR-072 (after AMAN's System > Lookups): this country's lookup library. Forms and service questions name a lookup by
-- code; a service version copies the active items in when it is submitted. Items are retired, never deleted.
CREATE TABLE country_lookup (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    country_code text NOT NULL CHECK (country_code = '{{country_code}}'),
    code text NOT NULL UNIQUE CHECK (code ~ '^[a-z][a-z0-9-]{0,39}$'),
    name_json text NOT NULL,
    created_by text NOT NULL,
    created_at timestamptz NOT NULL,
    updated_by text NOT NULL,
    updated_at timestamptz NOT NULL
);

CREATE TABLE country_lookup_item (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    lookup_id uuid NOT NULL REFERENCES country_lookup (id),
    code text NOT NULL CHECK (code ~ '^[A-Za-z0-9_-]{1,40}$'),
    label_json text NOT NULL,
    sort_index integer NOT NULL,
    active_from timestamptz NOT NULL,
    active_to timestamptz NULL,
    updated_by text NOT NULL,
    updated_at timestamptz NOT NULL,
    UNIQUE (lookup_id, code)
);
CREATE INDEX ix_country_lookup_item_lookup ON country_lookup_item (lookup_id, sort_index);

-- ADR-072: seed files put their service's lookups into the library as their own part.
ALTER TABLE seed_history DROP CONSTRAINT seed_history_part_check;
ALTER TABLE seed_history ADD CONSTRAINT seed_history_part_check CHECK (part IN ('sample', 'pack', 'risk', 'blocks', 'lookups'));
