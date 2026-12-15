-- Financial evidence in the vault (FR-FIN-003..016). File content, extraction and assertions are
-- encrypted with the vault field key; only derived assertions ever leave the vault.
CREATE TABLE financial_document (
    id uuid PRIMARY KEY,
    traveller_id uuid NOT NULL REFERENCES traveller (id),
    method text NOT NULL CHECK (method IN ('ocr', 'open-banking')),
    file_name text NOT NULL,
    media_type text NOT NULL,
    size_bytes bigint NOT NULL CHECK (size_bytes >= 0),
    content_hash text NOT NULL,
    content_protected text NULL,
    status text NOT NULL,
    provider text NOT NULL,
    document_class text NULL,
    extraction_protected text NULL,
    issues_json text NULL,
    assertions_protected text NULL,
    uploaded_at timestamptz NOT NULL,
    analysed_at timestamptz NULL
);

CREATE INDEX financial_document_traveller ON financial_document (traveller_id, uploaded_at DESC);
CREATE INDEX financial_document_hash ON financial_document (content_hash);
