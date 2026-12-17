-- ADR-058: encrypted document content may live in the country's object storage (RustFS, S3 API).
-- The row keeps the metadata and the object key; content_protected stays for content written before the switch
-- or with object storage off. A row never holds both.
ALTER TABLE traveller_attachment ADD COLUMN content_key text NULL;
ALTER TABLE traveller_attachment ADD CONSTRAINT ck_traveller_attachment_one_content CHECK (content_protected IS NULL OR content_key IS NULL);
ALTER TABLE financial_document ADD COLUMN content_key text NULL;
ALTER TABLE financial_document ADD CONSTRAINT ck_financial_document_one_content CHECK (content_protected IS NULL OR content_key IS NULL);
