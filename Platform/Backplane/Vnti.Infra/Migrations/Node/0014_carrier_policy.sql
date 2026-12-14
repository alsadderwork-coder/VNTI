-- FR-CRE-012: carrier check availability target and fallback per destination, versioned and published to the hub.
CREATE TABLE carrier_policy (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    country_code text NOT NULL CHECK (country_code = '{{country_code}}'),
    policy_version integer NOT NULL UNIQUE CHECK (policy_version > 0),
    availability_target_percent numeric(6,3) NOT NULL CHECK (availability_target_percent >= 99.5 AND availability_target_percent <= 100),
    fallback text NOT NULL CHECK (fallback IN ('contact-destination', 'standard-document-checks', 'do-not-board')),
    instructions text NOT NULL,
    contact text NOT NULL,
    created_by text NOT NULL,
    created_at timestamptz NOT NULL
);

CREATE TRIGGER carrier_policy_append_only BEFORE UPDATE OR DELETE ON carrier_policy
    FOR EACH ROW EXECUTE FUNCTION vnti_reject_modification();
