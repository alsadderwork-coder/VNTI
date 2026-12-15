-- ADR-030/031: no face gallery; each country's home service vets its travellers through its own provider.
-- Duplicate profiles are caught by an exact identity lookup (keyed HMAC), never by a biometric search.
ALTER TABLE traveller ADD COLUMN identity_lookup text NULL;
ALTER TABLE traveller ADD COLUMN vetting_basis text NULL CHECK (vetting_basis IN ('home', 'visited'));
CREATE INDEX ix_traveller_identity_lookup ON traveller (identity_lookup) WHERE identity_lookup IS NOT NULL;

ALTER TABLE evidence_record ADD COLUMN vetting_country text NULL CHECK (vetting_country ~ '^[A-Z]{2}$');
ALTER TABLE evidence_record ADD COLUMN vetting_basis text NULL CHECK (vetting_basis IN ('home', 'visited'));
