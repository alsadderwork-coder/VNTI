-- ADR-098: a trip the traveller cancelled is kept with that status.
ALTER TABLE trip_check DROP CONSTRAINT trip_check_status_check;
ALTER TABLE trip_check ADD CONSTRAINT trip_check_status_check CHECK (status IN ('Queued', 'Running', 'Clear', 'ActionNeeded', 'AwaitingOfficer', 'Cancelled'));
