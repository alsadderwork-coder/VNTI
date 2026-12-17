-- ADR-051 decision 6: the traveller's postal address and phone, encrypted by the vault field key.
ALTER TABLE traveller ADD COLUMN contact_protected text NULL;
