-- ADR-041: pre-travel checks of declared trips, and the run reopened for one.
CREATE TABLE trip_check (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    application_id uuid NOT NULL REFERENCES destination_application (id),
    home_trip_id uuid NOT NULL,
    mode text NOT NULL CHECK (mode IN ('air', 'sea', 'land')),
    carrier text NULL,
    service_number text NULL,
    arrival_date date NOT NULL,
    status text NOT NULL CHECK (status IN ('Queued', 'Running', 'Clear', 'ActionNeeded')),
    reasons text NULL,
    requested_at timestamptz NOT NULL,
    started_at timestamptz NULL,
    completed_at timestamptz NULL,
    UNIQUE (application_id, home_trip_id)
);

CREATE INDEX trip_check_application ON trip_check (application_id, requested_at);
CREATE UNIQUE INDEX ux_trip_check_running ON trip_check (application_id) WHERE status = 'Running';

ALTER TABLE workflow_instance ADD COLUMN trip_check_id uuid NULL REFERENCES trip_check (id);
