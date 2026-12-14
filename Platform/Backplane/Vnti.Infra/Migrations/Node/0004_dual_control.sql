-- Dual control for product publication (FR-AUD-010): a submitted version waits for a second supervisor.
ALTER TABLE product_version ADD COLUMN submitted_by text NULL;
ALTER TABLE product_version ADD COLUMN submitted_at timestamptz NULL;
ALTER TABLE product_version ADD CONSTRAINT ck_product_version_status
    CHECK (status IN ('Draft', 'AwaitingApproval', 'Published', 'Retired'));
ALTER TABLE product_version ADD CONSTRAINT ck_product_version_two_people
    CHECK (status NOT IN ('Published', 'Retired') OR submitted_by IS NULL OR published_by IS DISTINCT FROM submitted_by);
