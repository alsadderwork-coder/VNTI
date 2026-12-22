-- Ahmad, 22 December 2026: each country collects its own fee, so a country no longer publishes a payment mode or the
-- exchange rates it used to collect other countries' fees.
ALTER TABLE country_profile_entry DROP COLUMN payment_mode;
ALTER TABLE country_profile_entry DROP COLUMN exchange_rates_json;
