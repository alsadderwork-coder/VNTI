-- ADR-034: an authorisation granted to a first-time visitor (lower assurance), cleared at their first recorded entry.
ALTER TABLE authorisation ADD COLUMN first_visit boolean NOT NULL DEFAULT false;
