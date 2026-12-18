-- ADR-063 (walkthrough item 13): the note the traveller reads with the decision reason.
ALTER TABLE decision ADD COLUMN traveller_note text CHECK (traveller_note IS NULL OR length(traveller_note) <= 1000);
