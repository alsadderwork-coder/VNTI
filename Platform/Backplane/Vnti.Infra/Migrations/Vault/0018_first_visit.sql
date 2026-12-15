-- ADR-034: the destination's identity session link on an application, while its workflow waits for the traveller.
ALTER TABLE destination_draft ADD COLUMN identity_check_url text NULL;

-- ADR-034: a third vetting basis, firstVisit (never visited a member; destinations verify in their own workflows).
ALTER TABLE traveller DROP CONSTRAINT traveller_vetting_basis_check;
ALTER TABLE traveller ADD CONSTRAINT traveller_vetting_basis_check CHECK (vetting_basis IN ('home', 'visited', 'firstVisit'));
ALTER TABLE evidence_record DROP CONSTRAINT evidence_record_vetting_basis_check;
ALTER TABLE evidence_record ADD CONSTRAINT evidence_record_vetting_basis_check CHECK (vetting_basis IN ('home', 'visited', 'firstVisit'));
