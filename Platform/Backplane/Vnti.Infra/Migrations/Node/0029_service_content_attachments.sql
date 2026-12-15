-- ADR-040: documents received with an application, kept apart from the package and encrypted with the node field key;
-- the entry limit copied to the authorisation at grant.
CREATE TABLE case_attachment (
    id uuid PRIMARY KEY,
    application_id uuid NOT NULL REFERENCES destination_application (id),
    requirement_code text NOT NULL,
    file_name text NOT NULL,
    media_type text NOT NULL CHECK (media_type IN ('application/pdf', 'image/jpeg', 'image/png')),
    size_bytes integer NOT NULL CHECK (size_bytes > 0),
    sha256 text NOT NULL,
    content_protected text NULL,
    received_at timestamptz NOT NULL
);

CREATE INDEX case_attachment_application ON case_attachment (application_id);

ALTER TABLE authorisation ADD COLUMN max_entries integer NULL CHECK (max_entries IS NULL OR max_entries >= 1);
