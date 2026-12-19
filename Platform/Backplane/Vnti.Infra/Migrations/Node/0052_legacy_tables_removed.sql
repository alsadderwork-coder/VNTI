-- O39: the home-attestation cases (ADR-065) and the stay-compliance discrepancies and extensions (ADR-064) are no longer
-- used. No deployment holds real traveller data yet (demo and test stacks only, synthetic data), so their rows are deleted
-- with the tables instead of being archived.
DROP TABLE IF EXISTS movement_discrepancy;
DROP TABLE IF EXISTS home_attestation_case;
ALTER TABLE authorisation DROP COLUMN IF EXISTS stay_extension_days;
