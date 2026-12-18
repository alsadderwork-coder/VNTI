-- ADR-061 decision 6: what each country accepts from travellers not yet confirmed in person, from its published profile.
ALTER TABLE country_profile_entry ADD COLUMN accepts_partially_verified boolean NOT NULL DEFAULT true;
ALTER TABLE country_profile_entry ADD COLUMN trusts_other_confirmations boolean NOT NULL DEFAULT true;
