-- ADR-063 (walkthrough item 5): each country matches a new application against its OWN earlier applications and
-- decisions, by document number lookup or identity lookup (keyed HMACs of this node; nothing is asked of other countries).
ALTER TABLE destination_application ADD COLUMN identity_lookup text;
CREATE INDEX ix_destination_application_document_lookup ON destination_application (document_number_lookup);
CREATE INDEX ix_destination_application_identity_lookup ON destination_application (identity_lookup) WHERE identity_lookup IS NOT NULL;
