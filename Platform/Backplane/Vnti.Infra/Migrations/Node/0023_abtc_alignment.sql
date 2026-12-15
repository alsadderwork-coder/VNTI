-- ADR-028: priority destinations, fast-track lanes, lost-device status positions and home-country attestations.
ALTER TABLE destination_application ADD COLUMN priority boolean NOT NULL DEFAULT false;
ALTER TABLE authorisation ADD COLUMN fast_track boolean NOT NULL DEFAULT false;

-- A retired status list position stays INVALID for good; positions come from authorisation_status_index_seq and are never reused.
CREATE TABLE retired_status_index (
    id integer PRIMARY KEY CHECK (id >= 0),
    authorisation_id uuid NOT NULL REFERENCES authorisation (id),
    reason text NOT NULL,
    retired_at timestamptz NOT NULL
);

CREATE TRIGGER retired_status_index_append_only BEFORE UPDATE OR DELETE ON retired_status_index
    FOR EACH ROW EXECUTE FUNCTION vnti_reject_modification();

CREATE TABLE home_attestation_case (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    country_code text NOT NULL CHECK (country_code = '{{country_code}}'),
    request_id uuid NOT NULL UNIQUE,
    subject_id text NOT NULL,
    request_protected text NOT NULL,
    applicant_name_protected text NOT NULL,
    nationality text NOT NULL CHECK (nationality ~ '^[A-Z]{3}$'),
    status text NOT NULL CHECK (status IN ('Pending', 'Issued', 'Refused', 'Revoked')),
    received_at timestamptz NOT NULL,
    decided_by text NULL,
    reason text NULL,
    decided_at timestamptz NULL,
    attestation_id uuid NULL,
    attestation text NULL,
    expires_at timestamptz NULL,
    CHECK ((status = 'Pending') = (decided_at IS NULL)),
    CHECK ((status IN ('Issued', 'Revoked')) = (attestation IS NOT NULL))
);
CREATE INDEX ix_home_attestation_case_pending ON home_attestation_case (status, received_at);
