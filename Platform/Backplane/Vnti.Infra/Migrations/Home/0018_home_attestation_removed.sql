-- OP item 25: home-country attestations were removed; country profiles no longer say whether a country attests.
-- The tables of the old attestations (vault home_attestation_record, node home_attestation_case) stay, unused, until a
-- later clean-up decides what happens to their rows.
ALTER TABLE country_profile_entry DROP COLUMN home_attestation;
