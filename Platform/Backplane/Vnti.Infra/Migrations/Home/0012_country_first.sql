-- ADR-051: each country's waiting period after a refusal and its traveller portal, from its published profile.
ALTER TABLE country_profile_entry ADD COLUMN reapply_after_days integer NOT NULL DEFAULT 0 CHECK (reapply_after_days BETWEEN 0 AND 3650);
ALTER TABLE country_profile_entry ADD COLUMN traveller_portal_url text NULL;
