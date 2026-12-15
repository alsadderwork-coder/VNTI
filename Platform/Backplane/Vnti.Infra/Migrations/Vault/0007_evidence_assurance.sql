-- Biometric and provider provenance on evidence (FR-BIO-003, 004, 008; FR-KYC-007).
ALTER TABLE evidence_record
    ADD COLUMN modality text NULL,
    ADD COLUMN method text NULL,
    ADD COLUMN quality numeric(18,4) NULL CHECK (quality IS NULL OR (quality >= 0 AND quality <= 1)),
    ADD COLUMN processing_location text NULL,
    ADD COLUMN assurance_level integer NULL CHECK (assurance_level IS NULL OR assurance_level >= 0);
