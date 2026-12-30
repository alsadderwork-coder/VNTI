-- ADR-092: the question the traveller answered last (a second answer is refused) and what they sent, encrypted.
ALTER TABLE destination_draft ADD COLUMN answered_request_id uuid NULL;
ALTER TABLE destination_draft ADD COLUMN information_answer_protected text NULL;

-- ADR-095: on the home approval, this country's risk level and note for the other countries, encrypted.
ALTER TABLE destination_draft ADD COLUMN home_assessment_protected text NULL;

-- ADR-094: what the traveller is told about a suspension.
ALTER TABLE destination_draft ADD COLUMN suspended_until date NULL;
ALTER TABLE destination_draft ADD COLUMN reinstated_at timestamptz NULL;

-- ADR-093: the traveller confirmed that they travel with the passport of the approval.
ALTER TABLE traveller_trip ADD COLUMN passport_confirmed_at timestamptz NULL;
