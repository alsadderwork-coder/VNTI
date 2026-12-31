-- ADR-097: the queue tells a new application from a renewal. Empty for applications received before, where only the sealed
-- package knows it; the case page reads it from there.
ALTER TABLE destination_application ADD COLUMN renewal boolean NULL;
