-- ADR-073: the home service's verified copy of the operator's shared traveller home page content (one row).
CREATE TABLE shared_content_copy (
    id integer PRIMARY KEY CHECK (id = 1),
    version_number integer NOT NULL,
    body_json text NOT NULL,
    signed_bundle text NOT NULL,
    published_at timestamptz NOT NULL,
    fetched_at timestamptz NOT NULL
);
