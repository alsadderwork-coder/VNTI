-- ADR-058: encrypted case attachments may live in the country's object storage (RustFS, S3 API).
-- The row keeps the metadata and the object key; a row never holds both the content and a key.
ALTER TABLE case_attachment ADD COLUMN content_key text NULL;
ALTER TABLE case_attachment ADD CONSTRAINT ck_case_attachment_one_content CHECK (content_protected IS NULL OR content_key IS NULL);
