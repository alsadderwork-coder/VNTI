-- ADR-098: the products of a changed country pack reach a running demo stack as new versions; the history records for which file.
ALTER TABLE seed_history DROP CONSTRAINT seed_history_part_check;
ALTER TABLE seed_history ADD CONSTRAINT seed_history_part_check CHECK (part IN ('sample', 'pack', 'risk', 'blocks', 'lookups', 'products'));
