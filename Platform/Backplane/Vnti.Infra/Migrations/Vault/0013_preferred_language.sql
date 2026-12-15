-- FR-NOT-002: notifications in the traveller's language.
ALTER TABLE traveller ADD COLUMN preferred_language text NOT NULL DEFAULT 'en' CHECK (preferred_language IN ('en', 'ar'));
