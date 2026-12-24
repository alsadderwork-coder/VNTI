-- Portal colours each country set in its settings (Ahmad, 24 December 2026). Filled by the country's own profile message.
ALTER TABLE country_profile_entry
    ADD COLUMN primary_colour text NULL CHECK (primary_colour ~ '^#[0-9a-f]{6}$'),
    ADD COLUMN accent_colour text NULL CHECK (accent_colour ~ '^#[0-9a-f]{6}$'),
    ADD COLUMN sidebar_colour text NULL CHECK (sidebar_colour ~ '^#[0-9a-f]{6}$');
