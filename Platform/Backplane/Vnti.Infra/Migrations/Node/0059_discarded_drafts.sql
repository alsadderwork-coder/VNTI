-- ADR-083: the traveller discarded this application before paying it. It is not work for an officer.
ALTER TABLE destination_application ADD COLUMN discarded boolean NOT NULL DEFAULT false;
