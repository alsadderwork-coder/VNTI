-- ADR-086 (Ahmad, 29 December 2026): every new application and every renewal has its own identity check (passport and face).
ALTER TABLE traveller ADD COLUMN identity_checked_at timestamptz NULL;
ALTER TABLE traveller ADD COLUMN identity_used_at timestamptz NULL;
-- Travellers who already applied check again for their next application or renewal; the others have not used theirs.
UPDATE traveller t SET identity_used_at = now(), version = version + 1 WHERE EXISTS (SELECT 1 FROM submission s WHERE s.traveller_id = t.id);
