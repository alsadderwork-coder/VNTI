-- ADR-087: a trip whose identity check passed waits for the entry right it needs, and is sent for clearance once it is issued.
ALTER TABLE traveller_trip DROP CONSTRAINT traveller_trip_status_check;
ALTER TABLE traveller_trip ADD CONSTRAINT traveller_trip_status_check CHECK (status IN ('Checking', 'Clear', 'ActionNeeded', 'WaitingEntryRight', 'Cancelled'));
ALTER TABLE traveller_trip ADD COLUMN entry_right_id uuid NULL REFERENCES traveller_entry_right (id);
CREATE INDEX traveller_trip_waiting ON traveller_trip (entry_right_id) WHERE status = 'WaitingEntryRight';
