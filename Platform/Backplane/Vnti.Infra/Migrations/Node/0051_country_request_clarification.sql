-- O38: a provider may ask the requester to clarify a country request; the requester may withdraw an unanswered one.
ALTER TABLE cross_border_request ADD COLUMN clarifications_json text NULL;
ALTER TABLE cross_border_request DROP CONSTRAINT cross_border_request_status_check;
ALTER TABLE cross_border_request ADD CONSTRAINT cross_border_request_status_check
    CHECK (status IN ('Pending', 'Released', 'Refused', 'Undeliverable', 'InvalidResponse', 'NoRecord', 'ClarificationRequested', 'Withdrawn'));
