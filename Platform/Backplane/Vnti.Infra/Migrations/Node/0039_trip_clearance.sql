-- ADR-063 (walkthrough item 14): "Get clearance" per trip: what the traveller declared, the identity re-check, and a
-- trip held for an officer when the workflow does not clear trips by itself.
ALTER TABLE trip_check ADD COLUMN purpose text NULL;
ALTER TABLE trip_check ADD COLUMN stay_days integer NULL CHECK (stay_days IS NULL OR stay_days BETWEEN 1 AND 3650);
ALTER TABLE trip_check ADD COLUMN departure_at timestamptz NULL;
ALTER TABLE trip_check ADD COLUMN identity_rechecked boolean NOT NULL DEFAULT false;
ALTER TABLE trip_check ADD COLUMN decided_by text NULL;
ALTER TABLE trip_check DROP CONSTRAINT trip_check_status_check;
ALTER TABLE trip_check ADD CONSTRAINT trip_check_status_check CHECK (status IN ('Queued', 'Running', 'Clear', 'ActionNeeded', 'AwaitingOfficer'));
