-- Dual control for identity merge decisions (FR-AUD-010): a duplicate is proposed by one reviewer and confirmed by another.
ALTER TABLE duplicate_review ADD COLUMN proposed_by text NULL;
ALTER TABLE duplicate_review ADD COLUMN proposed_reason text NULL;
ALTER TABLE duplicate_review ADD COLUMN proposed_at timestamptz NULL;
ALTER TABLE duplicate_review ADD CONSTRAINT ck_duplicate_review_two_people
    CHECK (status <> 'ConfirmedDuplicate' OR (proposed_by IS NOT NULL AND resolved_by IS DISTINCT FROM proposed_by));
