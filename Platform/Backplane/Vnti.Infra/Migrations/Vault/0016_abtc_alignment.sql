-- ADR-028: employer on the profile, priority and renewal on drafts, expiry reminders, home-country attestations.
ALTER TABLE traveller ADD COLUMN employer_protected text NULL;
ALTER TABLE traveller ADD COLUMN employer_updated_at timestamptz NULL;

ALTER TABLE destination_draft ADD COLUMN priority boolean NOT NULL DEFAULT false;
ALTER TABLE destination_draft ADD COLUMN renews_draft_id uuid NULL REFERENCES destination_draft (id);
ALTER TABLE destination_draft ADD COLUMN expiry_reminder_sent_at timestamptz NULL;
CREATE INDEX ix_destination_draft_expiry ON destination_draft (valid_until) WHERE status = 'Granted' AND expiry_reminder_sent_at IS NULL;

CREATE TABLE home_attestation_record (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    traveller_id uuid NOT NULL REFERENCES traveller (id),
    document_id uuid NOT NULL REFERENCES travel_document (id),
    home_country text NOT NULL CHECK (home_country ~ '^[A-Z]{2}$'),
    status text NOT NULL CHECK (status IN ('Requested', 'Issued', 'Refused', 'Revoked')),
    requested_at timestamptz NOT NULL,
    decided_at timestamptz NULL,
    reason text NULL,
    attestation text NULL,
    expires_at timestamptz NULL,
    CHECK ((status = 'Issued') = (attestation IS NOT NULL AND expires_at IS NOT NULL) OR status = 'Revoked')
);
CREATE INDEX ix_home_attestation_record_traveller ON home_attestation_record (traveller_id, requested_at DESC);
CREATE UNIQUE INDEX ux_home_attestation_record_open ON home_attestation_record (traveller_id) WHERE status = 'Requested';
