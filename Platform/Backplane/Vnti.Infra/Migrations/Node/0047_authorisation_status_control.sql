-- OP items 21 to 24: the reason (country lookup code) and note of the latest status change, an optional end of a
-- suspension that the scheduler reinstates, and a pending revocation that a second supervisor approves.
ALTER TABLE authorisation ADD COLUMN status_reason_code text NULL;
ALTER TABLE authorisation ADD COLUMN status_note text NULL;
ALTER TABLE authorisation ADD COLUMN suspended_until timestamptz NULL;
ALTER TABLE authorisation ADD COLUMN revocation_requested_by text NULL;
ALTER TABLE authorisation ADD COLUMN revocation_requested_at timestamptz NULL;
ALTER TABLE authorisation ADD COLUMN revocation_reason_code text NULL;
ALTER TABLE authorisation ADD COLUMN revocation_note text NULL;
CREATE INDEX ix_authorisation_suspended_until ON authorisation (suspended_until) WHERE status = 'Suspended' AND suspended_until IS NOT NULL;
CREATE INDEX ix_authorisation_issued_at ON authorisation (issued_at);
CREATE INDEX ix_authorisation_document_lookup ON authorisation (document_number_lookup);
