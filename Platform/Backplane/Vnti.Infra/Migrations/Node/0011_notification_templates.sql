-- FR-NOT-002: traveller notification text per destination, event, language and channel, versioned.
-- Rows are never changed: a new text is a new version, and the newest version is used.
CREATE TABLE notification_template (
    id uuid PRIMARY KEY,
    version integer NOT NULL,
    country_code text NOT NULL CHECK (country_code = '{{country_code}}'),
    event_key text NOT NULL,
    language text NOT NULL,
    channel text NOT NULL,
    template_version integer NOT NULL CHECK (template_version > 0),
    subject text NOT NULL,
    body text NOT NULL,
    created_by text NOT NULL,
    created_at timestamptz NOT NULL,
    UNIQUE (event_key, language, channel, template_version)
);

CREATE TRIGGER notification_template_append_only BEFORE UPDATE OR DELETE ON notification_template
    FOR EACH ROW EXECUTE FUNCTION vnti_reject_modification();
