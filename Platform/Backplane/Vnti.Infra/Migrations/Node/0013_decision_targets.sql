-- FR-PAY-014: decision target per processing tier, set when the fee is paid.
ALTER TABLE destination_application ADD COLUMN decision_due_at timestamptz NULL;
CREATE INDEX ix_destination_application_due ON destination_application (decision_due_at) WHERE decided_at IS NULL;
