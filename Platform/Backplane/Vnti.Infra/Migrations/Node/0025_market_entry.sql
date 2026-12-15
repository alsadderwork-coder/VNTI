-- ADR-033 R1: the travel document type an authorisation is bound to (passport or national identity card).
-- R4: a lane enrolment carries no visa effect.
-- R2: registration in the destination's national ETA or eVisa system, with retry state per authorisation.
ALTER TABLE authorisation
    ADD COLUMN document_type text NOT NULL DEFAULT 'P',
    ADD COLUMN visa_effect boolean NOT NULL DEFAULT true,
    ADD COLUMN national_linked boolean NOT NULL DEFAULT false,
    ADD COLUMN national_reference text NULL,
    ADD COLUMN national_revision integer NOT NULL DEFAULT 0,
    ADD COLUMN national_synced_revision integer NULL,
    ADD COLUMN national_synced_at timestamptz NULL,
    ADD COLUMN national_sync_due_at timestamptz NULL,
    ADD COLUMN national_sync_attempts integer NOT NULL DEFAULT 0,
    ADD COLUMN national_sync_error text NULL;
CREATE INDEX ix_authorisation_national_due ON authorisation (national_sync_due_at) WHERE national_sync_due_at IS NOT NULL;
CREATE UNIQUE INDEX ux_authorisation_national_reference ON authorisation (national_reference) WHERE national_reference IS NOT NULL;
