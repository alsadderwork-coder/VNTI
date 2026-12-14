-- OpenID4VP presentation requests run by this node for its registered verifiers (FR-CRE-007, 008, 011).
-- Short-lived: rows are deleted a day after creation. The outcome is protected with the field key.
CREATE TABLE presentation_session (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    verifier_client_id text NOT NULL,
    claim_set text NOT NULL,
    state_hash text NOT NULL UNIQUE,
    nonce text NOT NULL,
    created_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL,
    responded_at timestamptz NULL,
    status text NOT NULL CHECK (status IN ('pending', 'completed', 'failed')),
    error text NULL,
    outcome_protected text NULL
);
CREATE INDEX ix_presentation_session_created ON presentation_session (created_at);
