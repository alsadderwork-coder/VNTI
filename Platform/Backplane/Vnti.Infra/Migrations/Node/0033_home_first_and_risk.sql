-- ADR-049 decision 5: this country's risk level of a case, its two axes and the criteria that matched.
ALTER TABLE destination_application ADD COLUMN risk_level text NULL CHECK (risk_level IN ('low', 'medium', 'high', 'critical'));
ALTER TABLE destination_application ADD COLUMN risk_likelihood integer NULL CHECK (risk_likelihood BETWEEN 1 AND 5);
ALTER TABLE destination_application ADD COLUMN risk_severity integer NULL CHECK (risk_severity BETWEEN 1 AND 5);
ALTER TABLE destination_application ADD COLUMN risk_json text NULL;
ALTER TABLE destination_application ADD COLUMN risk_assessed_at timestamptz NULL;

-- ADR-049 decision 4: the fee was collected by the first approving country.
ALTER TABLE destination_application ADD COLUMN prepaid_json text NULL;

-- ADR-049 decision 6: the nationality workflow a case runs.
ALTER TABLE workflow_instance ADD COLUMN variant text NULL;

-- ADR-049 decision 4: fees collected for another member, and fees a member collected for this country.
ALTER TABLE fee_ledger_entry DROP CONSTRAINT IF EXISTS fee_ledger_entry_kind_check;
ALTER TABLE fee_ledger_entry ADD CONSTRAINT fee_ledger_entry_kind_check CHECK (kind IN ('Collected', 'Refunded', 'ChargedBack', 'Exempted', 'CollectedByMember'));
ALTER TABLE fee_ledger_entry DROP CONSTRAINT IF EXISTS fee_ledger_entry_recipient_check;
ALTER TABLE fee_ledger_entry ADD CONSTRAINT fee_ledger_entry_recipient_check CHECK (recipient IN ('government', 'platform') OR recipient ~ '^member:[A-Z]{2}$');

-- ADR-049 decision 4: what this country collects for the destinations waiting on its approval, refunded when it does not approve.
ALTER TABLE destination_application ADD COLUMN collect_json text NULL;
ALTER TABLE destination_application ADD COLUMN member_share numeric(12, 2) NULL CHECK (member_share >= 0);
ALTER TABLE destination_application ADD COLUMN member_share_refunded_at timestamptz NULL;
CREATE INDEX ix_destination_application_member_share ON destination_application (status) WHERE member_share > 0 AND member_share_refunded_at IS NULL;
