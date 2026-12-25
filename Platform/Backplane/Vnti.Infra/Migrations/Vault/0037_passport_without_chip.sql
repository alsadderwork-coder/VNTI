-- ADR-079: a passport without a chip is accepted after an officer of the home country checked a picture of its page.
ALTER TABLE travel_document ADD COLUMN without_chip boolean NOT NULL DEFAULT false;
CREATE TABLE document_review (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    traveller_id uuid NOT NULL REFERENCES traveller (id),
    document_id uuid NOT NULL REFERENCES travel_document (id),
    status text NOT NULL CHECK (status IN ('Open', 'Accepted', 'PictureRequested', 'Refused', 'Superseded')),
    reviewed_by text NULL,
    note text NULL,
    created_at timestamptz NOT NULL,
    resolved_at timestamptz NULL,
    CHECK (status IN ('Open', 'Superseded') OR reviewed_by IS NOT NULL)
);
CREATE UNIQUE INDEX ux_document_review_open ON document_review (traveller_id) WHERE status = 'Open';
CREATE INDEX ix_document_review_created ON document_review (created_at);
