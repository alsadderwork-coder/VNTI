-- ADR-057: addresses the home service pulls CSCA material from, and the history of pulls and uploads. Public material
-- only (certificates, CRLs, master lists); what a pull brings in waits for approval in trust_anchor.
CREATE TABLE pkd_source (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    name text NOT NULL,
    url text NOT NULL,
    countries_json text NOT NULL,
    enabled boolean NOT NULL,
    pull_every_hours integer NOT NULL CHECK (pull_every_hours BETWEEN 0 AND 720),
    last_pulled_at timestamptz NULL,
    last_succeeded boolean NULL,
    last_result text NULL,
    created_by text NOT NULL,
    created_at timestamptz NOT NULL
);

CREATE TABLE pkd_import_run (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    source_id uuid NULL REFERENCES pkd_source (id) ON DELETE SET NULL,
    origin text NOT NULL CHECK (origin IN ('pull', 'scheduled', 'upload')),
    label text NOT NULL,
    actor text NOT NULL,
    ran_at timestamptz NOT NULL,
    succeeded boolean NOT NULL,
    certificates integer NOT NULL,
    staged integer NOT NULL,
    duplicates integer NOT NULL,
    skipped integer NOT NULL,
    crls_applied integer NOT NULL,
    crls_ignored integer NOT NULL,
    signers text NULL,
    problem text NULL
);

CREATE INDEX pkd_import_run_at ON pkd_import_run (ran_at DESC);
