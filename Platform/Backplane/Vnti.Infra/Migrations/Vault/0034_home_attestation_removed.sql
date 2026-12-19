-- O39: home-country attestations were removed (ADR-065). No deployment holds real traveller data yet (synthetic data
-- only), so the unused records are deleted with the table.
DROP TABLE IF EXISTS home_attestation_record;
