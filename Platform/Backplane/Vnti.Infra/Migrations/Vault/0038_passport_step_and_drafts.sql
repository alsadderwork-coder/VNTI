-- ADR-083: a passport whose chip the traveller's phone could not read goes the way of a passport without a chip, and says so.
ALTER TABLE travel_document ADD COLUMN chip_unreadable boolean NOT NULL DEFAULT false;
-- The chip read of the passport step, kept encrypted until the identity check passed (at most 30 days).
CREATE TABLE passport_chip_read (
    id uuid PRIMARY KEY REFERENCES travel_document (id),
    traveller_id uuid NOT NULL REFERENCES traveller (id),
    data_protected text NOT NULL,
    read_at timestamptz NOT NULL
);
CREATE INDEX ix_passport_chip_read_traveller ON passport_chip_read (traveller_id);
CREATE INDEX ix_passport_chip_read_read_at ON passport_chip_read (read_at);
-- An unpaid application the traveller discarded or replaced. It is shown to nobody and no late status brings it back.
ALTER TABLE submission ADD COLUMN discarded_at timestamptz NULL;
