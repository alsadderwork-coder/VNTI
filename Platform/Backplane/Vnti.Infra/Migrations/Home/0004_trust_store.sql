-- CSCA trust store (FR-ID-016): approved trust anchors with their source, importer and approver,
-- and the latest CRL verified against each CSCA. Certificates and CRLs are public material.
CREATE TABLE trust_anchor (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    issuing_country text NOT NULL CHECK (issuing_country ~ '^[A-Z]{3}$'),
    subject text NOT NULL,
    thumbprint text NOT NULL UNIQUE,
    certificate text NOT NULL,
    not_before timestamptz NOT NULL,
    not_after timestamptz NOT NULL,
    source text NOT NULL,
    status text NOT NULL,
    imported_by text NOT NULL,
    imported_at timestamptz NOT NULL,
    approved_by text NULL,
    approved_at timestamptz NULL,
    withdrawn_by text NULL,
    withdrawn_at timestamptz NULL,
    crl text NULL,
    crl_this_update timestamptz NULL,
    crl_next_update timestamptz NULL,
    revoked_serials text NULL,
    crl_imported_by text NULL,
    crl_imported_at timestamptz NULL,
    CHECK (approved_by IS NULL OR approved_by <> imported_by)
);

CREATE INDEX trust_anchor_country ON trust_anchor (issuing_country, status);
