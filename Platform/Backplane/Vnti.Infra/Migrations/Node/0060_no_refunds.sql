-- ADR-084: fees are not refundable. Past refunds stay in the append-only fee ledger and in payment_order.refunded_amount
-- and refund_requested_amount, which nothing writes any more (both default to 0).
UPDATE payment_order SET status = 'Paid', version = version + 1 WHERE status IN ('PartiallyRefunded', 'Refunded');
DROP INDEX IF EXISTS ix_destination_application_member_share;

-- The permission payments.refund is gone: out of the roles, and out of the exceptions still in force.
UPDATE staff_role SET permissions_json = (permissions_json::jsonb - 'payments.refund')::text, version = version + 1, updated_by = 'migration', updated_at = now()
WHERE permissions_json LIKE '%"payments.refund"%';
UPDATE permission_override SET revoked_by = 'migration', revoked_at = now(), version = version + 1 WHERE permission = 'payments.refund' AND revoked_at IS NULL;
