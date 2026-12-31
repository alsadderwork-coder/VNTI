-- ADR-098: a consent record keeps the version of the terms agreed to with it; when is the time of the consent.
ALTER TABLE consent_record ADD COLUMN terms_version integer NULL;
