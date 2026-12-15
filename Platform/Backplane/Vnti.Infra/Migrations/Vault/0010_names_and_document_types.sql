-- FR-ID-005: name variants in several scripts; FR-ID-006: several document types per traveller.
CREATE TABLE traveller_name (
    id uuid PRIMARY KEY,
    traveller_id uuid NOT NULL REFERENCES traveller (id),
    script text NOT NULL CHECK (script ~ '^[A-Z][a-z]{3}$'),
    purpose text NOT NULL CHECK (purpose IN ('native', 'alias', 'previous')),
    given_names_protected text NOT NULL,
    surname_protected text NOT NULL,
    transliteration_scheme text NULL,
    added_at timestamptz NOT NULL
);
CREATE INDEX ix_traveller_name_traveller ON traveller_name (traveller_id);

-- One active document per type and traveller; a number is unique per issuing state and type.
DROP INDEX ux_travel_document_active_number;
CREATE UNIQUE INDEX ux_travel_document_active_number ON travel_document (issuing_country, document_type, number_lookup) WHERE status = 'Active';
CREATE UNIQUE INDEX ux_travel_document_active_type ON travel_document (traveller_id, document_type) WHERE status = 'Active';
