-- Traveller movement and compliance (FR-MOV). PNR bookings, airline API events and authoritative
-- border events are separate tables: neither a booking nor an airline event proves a crossing.

CREATE TABLE passenger_booking (
    id uuid PRIMARY KEY,
    source text NOT NULL,
    source_record_id text NOT NULL,
    booking_reference text NOT NULL,
    document_number_lookup text NOT NULL,
    document_issuing_country text NOT NULL,
    expected_arrival date NOT NULL,
    expected_departure date NULL,
    inbound_flight text NULL,
    authorisation_id uuid NULL REFERENCES authorisation (id),
    received_at timestamptz NOT NULL,
    UNIQUE (source, source_record_id)
);

CREATE TABLE airline_event (
    id uuid PRIMARY KEY,
    source text NOT NULL,
    source_event_id text NOT NULL,
    flight text NOT NULL,
    event_type text NOT NULL,
    event_time timestamptz NOT NULL,
    document_number_lookup text NOT NULL,
    document_issuing_country text NOT NULL,
    authorisation_id uuid NULL REFERENCES authorisation (id),
    received_at timestamptz NOT NULL,
    UNIQUE (source, source_event_id)
);

CREATE TABLE movement_event (
    id uuid PRIMARY KEY,
    source text NOT NULL,
    source_event_id text NOT NULL,
    direction text NOT NULL CHECK (direction IN ('Entry', 'Exit')),
    event_time timestamptz NOT NULL,
    source_time_zone text NOT NULL,
    ingested_at timestamptz NOT NULL,
    checkpoint text NOT NULL,
    country_code text NOT NULL CHECK (country_code = '{{country_code}}'),
    document_reference text NOT NULL,
    document_number_lookup text NOT NULL,
    document_issuing_country text NOT NULL,
    identity_verification_ref text NULL,
    state text NOT NULL CHECK (state IN ('Active', 'Corrected', 'Reversed')),
    corrects_source_event_id text NULL,
    authorisation_id uuid NULL REFERENCES authorisation (id),
    UNIQUE (source, source_event_id)
);

CREATE INDEX movement_event_document ON movement_event (document_number_lookup, document_issuing_country, event_time);
CREATE INDEX movement_event_authorisation ON movement_event (authorisation_id, event_time);
CREATE INDEX passenger_booking_authorisation ON passenger_booking (authorisation_id);

CREATE TABLE movement_discrepancy (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    authorisation_id uuid NOT NULL REFERENCES authorisation (id),
    subject_id text NOT NULL,
    kind text NOT NULL,
    occurrence_key text NOT NULL,
    detail text NOT NULL,
    status text NOT NULL CHECK (status IN ('Open', 'Dismissed', 'Established')),
    detected_at timestamptz NOT NULL,
    reviewed_by text NULL,
    review_note text NULL,
    reviewed_at timestamptz NULL,
    UNIQUE (authorisation_id, kind, occurrence_key),
    CHECK (status = 'Open' OR (reviewed_by IS NOT NULL AND review_note IS NOT NULL))
);

CREATE INDEX movement_discrepancy_open ON movement_discrepancy (status, detected_at);

-- FR-MOV-009: an extension granted by the destination adds days to each permitted stay.
ALTER TABLE authorisation ADD COLUMN stay_extension_days integer NOT NULL DEFAULT 0 CHECK (stay_extension_days >= 0);
