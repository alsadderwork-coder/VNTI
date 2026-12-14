-- FR-PAY-006: refunds (full and partial), cancelled checkouts, disputes and chargebacks.
ALTER TABLE payment_order ADD COLUMN refunded_amount numeric(18,4) NOT NULL DEFAULT 0;
ALTER TABLE payment_order ADD COLUMN refund_requested_amount numeric(18,4) NOT NULL DEFAULT 0;
ALTER TABLE payment_order ADD CONSTRAINT payment_order_refund_bounds
    CHECK (refunded_amount >= 0 AND refund_requested_amount >= 0 AND refunded_amount <= amount AND refund_requested_amount <= amount);
