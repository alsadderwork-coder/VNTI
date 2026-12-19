-- OP item 26: workflow connections managed in the government portal under dual control.
CREATE TABLE workflow_connection_change (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    name text NOT NULL CHECK (name ~ '^[a-z][a-z0-9-]{1,39}$'),
    removal boolean NOT NULL,
    base_url text NOT NULL,
    allowed_host text NOT NULL,
    description text NULL,
    auth_header text NULL,
    auth_scheme text NULL,
    secret_protected text NULL,
    timeout_seconds integer NOT NULL CHECK (timeout_seconds BETWEEN 1 AND 60),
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
CREATE UNIQUE INDEX ux_workflow_connection_open ON workflow_connection_change (name) WHERE status = 'Proposed';
CREATE UNIQUE INDEX ux_workflow_connection_applied ON workflow_connection_change (name) WHERE status = 'Applied';
