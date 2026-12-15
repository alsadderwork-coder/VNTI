-- FR-ADM-001: adapter settings changed from the portal under dual control.
CREATE TABLE adapter_setting_change (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    adapter_id text NOT NULL,
    enabled boolean NOT NULL,
    timeout_seconds integer NOT NULL CHECK (timeout_seconds BETWEEN 1 AND 120),
    reason text NOT NULL,
    proposed_by text NOT NULL,
    proposed_at timestamptz NOT NULL,
    status text NOT NULL CHECK (status IN ('Proposed', 'Applied', 'Rejected', 'Superseded')),
    decided_by text NULL,
    decided_at timestamptz NULL,
    decision_note text NULL,
    CHECK (status = 'Proposed' OR decided_by IS NOT NULL),
    CHECK (status <> 'Applied' OR decided_by <> proposed_by)
);
CREATE UNIQUE INDEX ux_adapter_setting_open ON adapter_setting_change (adapter_id) WHERE status = 'Proposed';
CREATE UNIQUE INDEX ux_adapter_setting_applied ON adapter_setting_change (adapter_id) WHERE status = 'Applied';
