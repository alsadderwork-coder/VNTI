-- ADR-033 R5: the member countries whose lane credentials a country admits to its own lanes, comma-separated.
ALTER TABLE country_profile_entry ADD COLUMN lane_recognition text NOT NULL DEFAULT '';
