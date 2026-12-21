-- Ahmad 21 Dec 2026 (ADR-071): a connection may be approved to receive personal data from HTTP steps.
ALTER TABLE workflow_connection_change ADD COLUMN personal_data boolean NOT NULL DEFAULT false;

-- ADR-071: a Notification step may tell this country's officers; each recipient gets a row and marks it read.
CREATE TABLE staff_notification (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    recipient text NOT NULL,
    application_id uuid NULL REFERENCES destination_application (id),
    application_number text NULL,
    message text NOT NULL CHECK (length(message) <= 1000),
    created_at timestamptz NOT NULL,
    read_at timestamptz NULL
);
CREATE INDEX ix_staff_notification_recipient ON staff_notification (recipient, created_at DESC);
