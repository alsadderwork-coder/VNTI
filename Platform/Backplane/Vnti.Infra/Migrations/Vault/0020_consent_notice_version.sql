-- FR-AUD-005: a consent record names the version of the wording the traveller agreed to (ADR-037).
ALTER TABLE consent_record ADD COLUMN notice_version text NOT NULL DEFAULT 'unversioned';
