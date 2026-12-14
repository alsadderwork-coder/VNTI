-- FR-AUD-004: case content retention per destination, with legal hold.
ALTER TABLE destination_application ADD COLUMN content_redacted_at timestamptz NULL;
ALTER TABLE destination_application ADD COLUMN legal_hold boolean NOT NULL DEFAULT false;
ALTER TABLE destination_application ADD COLUMN legal_hold_reason text NULL;
ALTER TABLE destination_application ADD CONSTRAINT ck_destination_application_hold_reason CHECK (NOT legal_hold OR legal_hold_reason IS NOT NULL);
CREATE INDEX ix_destination_application_retention ON destination_application (decided_at) WHERE content_redacted_at IS NULL AND NOT legal_hold;
