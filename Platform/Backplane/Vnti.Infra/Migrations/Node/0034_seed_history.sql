-- ADR-050: seed files applied to this node (after AMAN's seed history), by file and part, with the checksum applied.
CREATE TABLE seed_history (
    id uuid PRIMARY KEY,
    file_name text NOT NULL,
    part text NOT NULL CHECK (part IN ('sample', 'pack')),
    checksum text NOT NULL CHECK (checksum ~ '^[0-9A-F]{64}$'),
    applied_at timestamptz NOT NULL,
    applied_by text NOT NULL,
    UNIQUE (file_name, part)
);
