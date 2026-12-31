-- ADR-097 (Ahmad, 31 December 2026): the person who brings a CSCA certificate in may put it in use, so importer and approver
-- may be the same. Who they are stays recorded.
ALTER TABLE trust_anchor DROP CONSTRAINT trust_anchor_check;
