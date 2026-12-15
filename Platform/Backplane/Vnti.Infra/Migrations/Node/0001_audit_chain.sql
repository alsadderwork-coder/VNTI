-- 0001 audit chain. Append-only, hash-chained audit log (FR-AUD-003, ADR-014).
-- Node store: every country-owned table pins country_code to this node's country (data-isolation-strategy.md section 3).

CREATE TABLE audit_chain_head (
    id integer PRIMARY KEY CHECK (id = 1),
    last_sequence bigint NOT NULL,
    last_hash text NOT NULL
);

INSERT INTO audit_chain_head (id, last_sequence, last_hash)
VALUES (1, 0, '0000000000000000000000000000000000000000000000000000000000000000');

CREATE TABLE audit_event (
    id uuid PRIMARY KEY,
    sequence bigint NOT NULL UNIQUE CHECK (sequence > 0),
    occurred_at timestamptz NOT NULL,
    country_code text NOT NULL CHECK (country_code = '{{country_code}}'),
    actor_id text NOT NULL,
    actor_role text NULL,
    action text NOT NULL,
    target_type text NULL,
    target_id text NULL,
    outcome text NOT NULL,
    reason text NULL,
    purpose text NULL,
    correlation_id text NULL,
    previous_hash text NOT NULL,
    hash text NOT NULL
);

CREATE FUNCTION vnti_reject_modification() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'table % is append-only', TG_TABLE_NAME USING ERRCODE = 'insufficient_privilege';
END;
$$;

CREATE TRIGGER audit_event_append_only
BEFORE UPDATE OR DELETE ON audit_event
FOR EACH ROW EXECUTE FUNCTION vnti_reject_modification();

CREATE TRIGGER audit_event_no_truncate
BEFORE TRUNCATE ON audit_event
FOR EACH STATEMENT EXECUTE FUNCTION vnti_reject_modification();
