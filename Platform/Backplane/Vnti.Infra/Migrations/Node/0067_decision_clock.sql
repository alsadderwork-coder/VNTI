-- ADR-098: the time to decide stands still while the traveller has to answer, and the staff are told when it runs out.
ALTER TABLE destination_application
    ADD COLUMN decision_warn_at timestamptz NULL,
    ADD COLUMN decision_paused_at timestamptz NULL,
    ADD COLUMN decision_warned_at timestamptz NULL,
    ADD COLUMN decision_late_told_at timestamptz NULL;
UPDATE destination_application SET decision_warn_at = decision_due_at - (decision_due_at - received_at) / 4 WHERE decision_due_at IS NOT NULL AND decision_due_at > received_at;
UPDATE destination_application SET decision_paused_at = updated_at WHERE status = 'InformationRequested' AND decision_due_at IS NOT NULL;
CREATE INDEX ix_destination_application_decision ON destination_application (decision_due_at) WHERE decided_at IS NULL AND decision_due_at IS NOT NULL;
-- Cases already late or near it before this change show it, but do not send a notice each.
UPDATE destination_application SET decision_warned_at = now() WHERE decision_warn_at < now();
UPDATE destination_application SET decision_late_told_at = now() WHERE decision_due_at < now();
