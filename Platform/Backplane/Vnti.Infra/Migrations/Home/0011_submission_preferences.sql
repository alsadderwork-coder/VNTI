-- ADR-049 decision 9: the submission preferences each country publishes in its profile.
ALTER TABLE country_profile_entry ADD COLUMN accepts_non_member_nationals boolean NOT NULL DEFAULT true;
ALTER TABLE country_profile_entry ADD COLUMN payment_mode text NULL CHECK (payment_mode IN ('perCountry', 'single'));
ALTER TABLE country_profile_entry ADD COLUMN card_issue text NULL CHECK (card_issue IN ('automatic', 'onRequest'));
ALTER TABLE country_profile_entry ADD COLUMN exchange_rates_json text NULL;
