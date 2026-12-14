-- Chip evidence captured for VNTI's own Passive Authentication (FR-ID-015). The SOD carries only
-- data group hashes and the Document Signer certificate; DG1 is encrypted; DG2 is not stored.
ALTER TABLE travel_document
    ADD COLUMN chip_sod text NULL,
    ADD COLUMN chip_dg1_protected text NULL,
    ADD COLUMN chip_csca_thumbprint text NULL,
    ADD COLUMN chip_detail text NULL,
    ADD COLUMN chip_checked_at timestamptz NULL;
