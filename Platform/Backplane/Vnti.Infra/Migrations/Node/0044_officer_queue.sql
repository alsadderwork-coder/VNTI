-- OP items 2, 6, 7, 19: protected name lookups for exact name search, the person lookup another member matches on
-- (passport number + issuing country + date of birth), and when a claim was taken and last worked on.
ALTER TABLE destination_application ADD COLUMN name_lookup text NULL;
ALTER TABLE destination_application ADD COLUMN surname_lookup text NULL;
ALTER TABLE destination_application ADD COLUMN person_lookup text NULL;
CREATE INDEX ix_destination_application_name_lookup ON destination_application (name_lookup);
CREATE INDEX ix_destination_application_surname_lookup ON destination_application (surname_lookup);
CREATE INDEX ix_destination_application_person_lookup ON destination_application (person_lookup);
CREATE INDEX ix_destination_application_received ON destination_application (received_at);

ALTER TABLE review_task ADD COLUMN claimed_at timestamptz NULL;
ALTER TABLE review_task ADD COLUMN last_activity_at timestamptz NULL;
UPDATE review_task SET claimed_at = created_at, last_activity_at = created_at WHERE status = 'Claimed';
