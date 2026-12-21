-- Ahmad 21 December 2026: seed files carry reusable workflow blocks, applied as part "blocks" after the risk matrices
-- and before the products that place them.
ALTER TABLE seed_history DROP CONSTRAINT seed_history_part_check;
ALTER TABLE seed_history ADD CONSTRAINT seed_history_part_check CHECK (part IN ('sample', 'pack', 'risk', 'blocks'));
