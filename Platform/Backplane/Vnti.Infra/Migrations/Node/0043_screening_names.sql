-- ADR-063 (walkthrough item 11): every name the destination received is screened; each hit names the one that matched.
ALTER TABLE screening_hit ADD COLUMN matched_name text CHECK (matched_name IS NULL OR length(matched_name) <= 40);
