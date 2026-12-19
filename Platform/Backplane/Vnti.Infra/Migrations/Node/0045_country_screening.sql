-- OP item 11: the country's screening workflow in front of the service's workflow, copied for the case at receipt.
ALTER TABLE workflow_instance ADD COLUMN workflow_json text NULL;
