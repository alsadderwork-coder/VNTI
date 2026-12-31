-- ADR-098: the small picture of a document on the case page, encrypted like the document and removed with it.
ALTER TABLE case_attachment ADD COLUMN picture_protected text NULL;
ALTER TABLE case_attachment ADD COLUMN picture_made_at timestamptz NULL;
