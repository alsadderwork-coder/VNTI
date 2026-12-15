-- ADR-037: destination answers sealed to the destination node's key; the home service stores the JWE only.
ALTER TABLE destination_draft ADD COLUMN sealed_answers text NULL;
