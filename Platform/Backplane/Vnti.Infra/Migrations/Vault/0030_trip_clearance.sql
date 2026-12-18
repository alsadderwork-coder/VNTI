-- ADR-063 (walkthrough item 14): "Get clearance" per trip.
ALTER TABLE traveller_trip ADD COLUMN departure_at timestamptz NULL;
ALTER TABLE traveller_trip ADD COLUMN purpose text NULL;
ALTER TABLE traveller_trip ADD COLUMN stay_days integer NULL CHECK (stay_days IS NULL OR stay_days BETWEEN 1 AND 3650);
ALTER TABLE traveller_trip ADD COLUMN identity_rechecked boolean NOT NULL DEFAULT false;
