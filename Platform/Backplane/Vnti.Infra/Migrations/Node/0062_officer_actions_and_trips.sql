-- ADR-092: a case is claimed by opening it. The mark says that nothing was done on it yet, so opening another case lets go of it.
ALTER TABLE review_task ADD COLUMN opened_only boolean NOT NULL DEFAULT false;
CREATE INDEX ix_review_task_claimed_by ON review_task (claimed_by) WHERE status = 'Claimed';

-- ADR-092: when the traveller answered the latest question; empty again after a decision or a new question ("Resubmitted").
ALTER TABLE destination_application ADD COLUMN resubmitted_at timestamptz NULL;

-- ADR-095: other countries wait for this country's decision (the badge "First approver"), and what the officer tells them.
ALTER TABLE destination_application ADD COLUMN first_approver boolean NULL;
ALTER TABLE decision ADD COLUMN note_for_countries text NULL;

-- ADR-092: the officer asked for the checks to run again; the run then always ends at an officer.
ALTER TABLE workflow_instance ADD COLUMN checks_again boolean NOT NULL DEFAULT false;

-- ADR-093: the workflow a trip runs, copied when the trip starts, so a later change in Country settings does not touch it.
ALTER TABLE workflow_instance ADD COLUMN trip_workflow_json text NULL;

-- ADR-094: a request that waits for a supervisor may be to suspend, reinstate or revoke, no longer only to revoke.
ALTER TABLE authorisation RENAME COLUMN revocation_requested_by TO pending_by;
ALTER TABLE authorisation RENAME COLUMN revocation_requested_at TO pending_at;
ALTER TABLE authorisation RENAME COLUMN revocation_reason_code TO pending_reason_code;
ALTER TABLE authorisation RENAME COLUMN revocation_note TO pending_note;
ALTER TABLE authorisation ADD COLUMN pending_action text NULL CHECK (pending_action IN ('suspend', 'reinstate', 'revoke'));
ALTER TABLE authorisation ADD COLUMN pending_until timestamptz NULL;
UPDATE authorisation SET pending_action = 'revoke' WHERE pending_by IS NOT NULL;

ALTER TABLE staff_notification ADD COLUMN code text NULL;

-- ADR-093: what the traveller confirmed about the passport, what this country's own system answered about unpaid fines, and
-- why an officer decided as they did.
ALTER TABLE trip_check ADD COLUMN passport_confirmed_at timestamptz NULL;
ALTER TABLE trip_check ADD COLUMN fines_result text NULL CHECK (fines_result IN ('none', 'unpaid', 'not-checked'));
ALTER TABLE trip_check ADD COLUMN fines_amount numeric(18, 4) NULL;
ALTER TABLE trip_check ADD COLUMN fines_currency text NULL CHECK (length(fines_currency) = 3);
ALTER TABLE trip_check ADD COLUMN fines_reference text NULL;
ALTER TABLE trip_check ADD COLUMN fines_checked_at timestamptz NULL;
ALTER TABLE trip_check ADD COLUMN decision_note text NULL;
CREATE INDEX ix_trip_check_arrival_date ON trip_check (arrival_date);

-- ADR-095: own permissions for the cases of the country's citizens. Everyone who could see or decide cases until now keeps
-- both kinds; the country takes away what it wants.
UPDATE staff_role SET permissions_json = (permissions_json::jsonb || '["citizens.read"]'::jsonb)::text, version = version + 1, updated_by = 'migration', updated_at = now()
WHERE permissions_json::jsonb ? 'applications.read' AND NOT permissions_json::jsonb ? 'citizens.read';
UPDATE staff_role SET permissions_json = (permissions_json::jsonb || '["citizens.decide"]'::jsonb)::text, version = version + 1, updated_by = 'migration', updated_at = now()
WHERE permissions_json::jsonb ? 'applications.decide' AND NOT permissions_json::jsonb ? 'citizens.decide';
-- ADR-092: the officer who decides may run the checks again; "return to a step" and "stop the workflow" were for supervisors.
UPDATE staff_role SET permissions_json = (permissions_json::jsonb || '["workflow.control"]'::jsonb)::text, version = version + 1, updated_by = 'migration', updated_at = now()
WHERE permissions_json::jsonb ? 'applications.decide' AND NOT permissions_json::jsonb ? 'workflow.control';
INSERT INTO permission_override (id, version, account_id, permission, is_grant, starts_at, ends_at, reason, created_by, created_at)
SELECT gen_random_uuid(), 1, account_id, replace(permission, 'applications.', 'citizens.'), is_grant, starts_at, ends_at, reason, created_by, created_at
FROM permission_override WHERE permission IN ('applications.read', 'applications.decide') AND revoked_at IS NULL;
