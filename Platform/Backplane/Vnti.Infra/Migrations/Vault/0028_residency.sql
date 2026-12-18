-- ADR-061: residents of a member country (basis resident), the confirmed permit, and in-person confirmations.
ALTER TABLE traveller DROP CONSTRAINT traveller_vetting_basis_check;
ALTER TABLE traveller ADD CONSTRAINT traveller_vetting_basis_check CHECK (vetting_basis IN ('home', 'visited', 'firstVisit', 'resident'));
ALTER TABLE evidence_record DROP CONSTRAINT evidence_record_vetting_basis_check;
ALTER TABLE evidence_record ADD CONSTRAINT evidence_record_vetting_basis_check CHECK (vetting_basis IN ('home', 'visited', 'firstVisit', 'resident'));
ALTER TABLE traveller ADD COLUMN residence_permit_protected text NULL;
ALTER TABLE traveller ADD COLUMN residence_valid_until date NULL;

-- One fact per country: "confirmed in person by <country> on <date>" (ADR-061 decision 5).
CREATE TABLE in_person_confirmation (
    id uuid PRIMARY KEY,
    traveller_id uuid NOT NULL REFERENCES traveller (id),
    country text NOT NULL CHECK (country ~ '^[A-Z]{2}$'),
    confirmed_at timestamptz NOT NULL,
    draft_id uuid NOT NULL,
    recorded_at timestamptz NOT NULL,
    UNIQUE (traveller_id, country)
);
