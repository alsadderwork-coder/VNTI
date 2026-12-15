-- ADR-007: parallel branches, timers and wait-for-event in the workflow runtime.
CREATE TABLE workflow_branch (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    instance_id uuid NOT NULL REFERENCES workflow_instance (id),
    parallel_step_id text NOT NULL,
    start_step_id text NOT NULL,
    current_step_id text NOT NULL,
    status text NOT NULL CHECK (status IN ('Running', 'Waiting', 'Completed')),
    updated_at timestamptz NOT NULL,
    UNIQUE (instance_id, parallel_step_id, start_step_id)
);

CREATE TABLE workflow_wait (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    instance_id uuid NOT NULL REFERENCES workflow_instance (id),
    application_id uuid NOT NULL REFERENCES destination_application (id),
    branch_id uuid NULL REFERENCES workflow_branch (id),
    step_id text NOT NULL,
    kind text NOT NULL CHECK (kind IN ('Timer', 'Event')),
    event_name text NULL,
    due_at timestamptz NULL,
    status text NOT NULL CHECK (status IN ('Open', 'Fired', 'TimedOut', 'Cancelled')),
    resolved_by text NULL,
    created_at timestamptz NOT NULL,
    resolved_at timestamptz NULL,
    CHECK (kind = 'Event' OR (event_name IS NULL AND due_at IS NOT NULL)),
    CHECK (kind = 'Timer' OR event_name IS NOT NULL)
);
CREATE INDEX ix_workflow_wait_due ON workflow_wait (due_at) WHERE status = 'Open' AND due_at IS NOT NULL;
CREATE INDEX ix_workflow_wait_application ON workflow_wait (application_id) WHERE status = 'Open';
