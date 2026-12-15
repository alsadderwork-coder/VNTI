-- FR-PAY-008, 009: append-only fee ledger by line, recipient and account code.
CREATE TABLE fee_ledger_entry (
    id uuid PRIMARY KEY,
    payment_order_id uuid NULL REFERENCES payment_order (id),
    application_id uuid NOT NULL REFERENCES destination_application (id),
    kind text NOT NULL CHECK (kind IN ('Collected', 'Refunded', 'ChargedBack', 'Exempted')),
    line_code text NOT NULL,
    recipient text NOT NULL CHECK (recipient IN ('government', 'platform')),
    account_code text NULL,
    amount numeric(18,4) NOT NULL,
    tax_amount numeric(18,4) NOT NULL,
    currency text NOT NULL,
    reference text NULL,
    occurred_at timestamptz NOT NULL
);
CREATE INDEX ix_fee_ledger_entry_occurred ON fee_ledger_entry (occurred_at);
CREATE INDEX ix_fee_ledger_entry_order ON fee_ledger_entry (payment_order_id);

CREATE TRIGGER fee_ledger_entry_append_only BEFORE UPDATE OR DELETE ON fee_ledger_entry FOR EACH ROW EXECUTE FUNCTION vnti_reject_modification();
