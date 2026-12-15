-- ADR-028: public copy of each country's profile (participation tier, home attestation offer, fast-track lanes),
-- written only by that country's node.
CREATE TABLE country_profile_entry (
    id text PRIMARY KEY CHECK (id ~ '^[A-Z]{2}$'),
    version integer NOT NULL,
    participation text NOT NULL CHECK (participation IN ('full', 'lanesOnly')),
    home_attestation boolean NOT NULL,
    nationality_code text NULL CHECK (nationality_code ~ '^[A-Z]{3}$'),
    fast_track_lanes text NULL,
    published_at timestamptz NOT NULL,
    CHECK (NOT home_attestation OR nationality_code IS NOT NULL)
);
