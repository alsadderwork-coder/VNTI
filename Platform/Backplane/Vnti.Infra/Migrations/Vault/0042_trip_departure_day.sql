-- ADR-097 (Ahmad, 31 December 2026): a trip has a day of departure and no time. The time given before stays in departure_at,
-- which nothing reads any more.
ALTER TABLE traveller_trip ADD COLUMN departure_date date;
UPDATE traveller_trip SET departure_date = (departure_at AT TIME ZONE 'UTC')::date WHERE departure_at IS NOT NULL;
