-- Identity continuity across passport renewal and change of name or nationality (FR-ID-011).
CREATE TABLE identity_continuity_case (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    traveller_id uuid NOT NULL REFERENCES traveller (id),
    document_id uuid NOT NULL REFERENCES travel_document (id),
    change text NOT NULL CHECK (change IN ('Renewal', 'Name', 'Nationality', 'NameAndNationality')),
    status text NOT NULL CHECK (status IN ('AwaitingVerification', 'Resolved', 'Review', 'Approved', 'Rejected', 'Withdrawn')),
    reason text NOT NULL,
    proposed_protected text NULL,
    before_protected text NULL,
    findings text NULL,
    resolved_by text NULL,
    decision_note text NULL,
    created_at timestamptz NOT NULL,
    resolved_at timestamptz NULL
);
CREATE INDEX ix_identity_continuity_case_status ON identity_continuity_case (status, created_at);
CREATE UNIQUE INDEX ux_identity_continuity_case_one_open ON identity_continuity_case (traveller_id) WHERE status IN ('AwaitingVerification', 'Review');
