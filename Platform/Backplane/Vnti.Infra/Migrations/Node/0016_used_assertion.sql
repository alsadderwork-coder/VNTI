-- Verifier client assertion ids already used (RFC 7523 section 3), shared by every replica of the node.
CREATE TABLE used_assertion (
    assertion_key text PRIMARY KEY,
    expires_at timestamptz NOT NULL
);
CREATE INDEX ix_used_assertion_expiry ON used_assertion (expires_at);
