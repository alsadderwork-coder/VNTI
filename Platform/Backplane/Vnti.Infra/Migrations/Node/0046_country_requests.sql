-- OP items 18 and 19 (ADR-066): country requests go directly between nodes and match the person by passport, issuing
-- country and date of birth; the provider's response target is shared with the requester; optional free text both ways.
ALTER TABLE cross_border_request ADD COLUMN due_at timestamptz NULL;
ALTER TABLE cross_border_request ADD COLUMN extra_requested text NULL;
ALTER TABLE cross_border_request ADD COLUMN extra_shared text NULL;
ALTER TABLE cross_border_request ADD COLUMN matched_subjects text NULL;
ALTER TABLE cross_border_request DROP CONSTRAINT cross_border_request_status_check;
ALTER TABLE cross_border_request ADD CONSTRAINT cross_border_request_status_check
    CHECK (status IN ('Pending', 'Released', 'Refused', 'Undeliverable', 'InvalidResponse', 'NoRecord'));
CREATE INDEX ix_cross_border_request_requested ON cross_border_request (direction, requested_at DESC);
