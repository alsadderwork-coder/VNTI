-- ADR-040: documents a traveller uploads for one destination's service, encrypted with the vault field key.
CREATE TABLE traveller_attachment (
    id uuid PRIMARY KEY,
    traveller_id uuid NOT NULL REFERENCES traveller (id),
    destination text NOT NULL CHECK (destination ~ '^[A-Z]{2}$'),
    product_code text NOT NULL,
    requirement_code text NOT NULL,
    file_name text NOT NULL,
    media_type text NOT NULL CHECK (media_type IN ('application/pdf', 'image/jpeg', 'image/png')),
    size_bytes integer NOT NULL CHECK (size_bytes > 0),
    sha256 text NOT NULL,
    content_protected text NULL,
    draft_id uuid NULL REFERENCES destination_draft (id),
    uploaded_at timestamptz NOT NULL,
    sent_at timestamptz NULL
);

CREATE INDEX traveller_attachment_owner ON traveller_attachment (traveller_id, destination, product_code);
CREATE INDEX traveller_attachment_draft ON traveller_attachment (draft_id) WHERE draft_id IS NOT NULL;
CREATE INDEX traveller_attachment_unbound ON traveller_attachment (uploaded_at) WHERE draft_id IS NULL;
