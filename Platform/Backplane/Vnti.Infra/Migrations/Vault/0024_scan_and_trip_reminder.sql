-- O14: the malware scanner's verdict on each stored upload (infected files are refused, never stored).
ALTER TABLE traveller_attachment ADD COLUMN scan_verdict text NULL CHECK (scan_verdict IN ('clean', 'notScanned', 'unavailable'));
ALTER TABLE traveller_attachment ADD COLUMN scan_engine text NULL;

-- O15: one reminder per trip before arrival.
ALTER TABLE traveller_trip ADD COLUMN reminder_sent_at timestamptz NULL;
CREATE INDEX traveller_trip_reminder_due ON traveller_trip (arrival_date) WHERE reminder_sent_at IS NULL AND status <> 'Cancelled';
