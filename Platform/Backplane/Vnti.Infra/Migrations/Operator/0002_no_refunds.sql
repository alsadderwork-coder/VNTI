-- ADR-084: fees are not refundable. Past refunds stay in the operator's ledger and in operator_payment.refunded, which
-- nothing writes any more.
ALTER TABLE operator_payment ALTER COLUMN refunded SET DEFAULT 0;
UPDATE operator_payment SET status = 'paid', version = version + 1 WHERE status IN ('refunded', 'partially-refunded');
