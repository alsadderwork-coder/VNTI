-- FR-CRE-012: public copy of each destination's current carrier policy, so carriers can read the
-- fallback while that destination's node is down.
CREATE TABLE carrier_policy_entry (
    id text PRIMARY KEY,
    version integer NOT NULL,
    policy_version integer NOT NULL,
    policy_json text NOT NULL,
    published_at timestamptz NOT NULL
);
