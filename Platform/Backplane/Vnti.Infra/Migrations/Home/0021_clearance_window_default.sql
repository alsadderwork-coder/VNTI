-- Ahmad 23 December 2026: a trip is added at most 7 days before departure unless the destination set another window. Rows
-- are filled by each destination's own profile, which its node sends again when it starts.
ALTER TABLE country_profile_entry ALTER COLUMN clearance_window_hours SET DEFAULT 168;
