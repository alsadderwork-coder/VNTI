-- Data subject requests and profile corrections (FR-AUD-007, FR-ID-013). Personal values are encrypted.
CREATE TABLE data_subject_request (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    traveller_id uuid NOT NULL REFERENCES traveller (id),
    kind text NOT NULL CHECK (kind IN ('Correction', 'Restriction', 'Deletion')),
    status text NOT NULL CHECK (status IN ('Open', 'Approved', 'Rejected')),
    reason text NOT NULL,
    proposed_protected text NULL,
    before_protected text NULL,
    after_protected text NULL,
    created_at timestamptz NOT NULL,
    decided_by text NULL,
    decision_note text NULL,
    decided_at timestamptz NULL,
    erasure_due_at timestamptz NULL,
    erased_at timestamptz NULL
);
CREATE INDEX ix_data_subject_request_open ON data_subject_request (status, created_at);
CREATE UNIQUE INDEX ux_data_subject_request_one_open ON data_subject_request (traveller_id, kind) WHERE status = 'Open';
CREATE INDEX ix_data_subject_request_erasure ON data_subject_request (erasure_due_at) WHERE erased_at IS NULL AND erasure_due_at IS NOT NULL;
