-- ADR-047: the traveller service's copy of what this country's node granted each other member. Written only from the
-- node's signed message; holds no secret and no TOTP key.
CREATE TABLE country_grant (
    id text PRIMARY KEY CHECK (id ~ '^[A-Z]{2}$'),
    version integer NOT NULL,
    client_id text NOT NULL,
    status text NOT NULL CHECK (status IN ('Pending', 'Active', 'Suspended')),
    permissions_json text NOT NULL,
    networks_json text NOT NULL,
    revision integer NOT NULL,
    updated_at timestamptz NOT NULL
);
