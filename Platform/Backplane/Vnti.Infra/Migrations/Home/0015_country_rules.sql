-- ADR-063 (walkthrough items 8, 14, 15): country rules the home service checks before payment, and the trip clearance
-- window, from each country's published profile.
ALTER TABLE country_profile_entry ADD COLUMN minimum_age integer NOT NULL DEFAULT 18;
ALTER TABLE country_profile_entry ADD COLUMN minimum_passport_validity_months integer NOT NULL DEFAULT 6;
ALTER TABLE country_profile_entry ADD COLUMN chip_passport_required boolean NOT NULL DEFAULT false;
ALTER TABLE country_profile_entry ADD COLUMN clearance_window_hours integer NOT NULL DEFAULT 24;
