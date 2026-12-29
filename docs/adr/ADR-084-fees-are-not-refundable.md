# ADR-084: Fees are not refundable, and a late payment opens a discarded application again

- Status: Accepted for implementation (Ahmad, 29 December 2026, 08:31, 08:33 and 08:36 UTC). Decision 4 is a recommendation
  recorded as assumption A461
- Date: 29 December 2026
- Amends: ADR-049 decision 4 (share returned on a refusal), ADR-073 (refunds through the operator), ADR-083 decision 8
  (a payment after a discard is refunded)

## Context

Ahmad: "lets remove the refund from the system , we dont have refund here". Until now a supervisor could refund a paid case,
and two jobs refunded by themselves: the share collected for other countries, and the payment of a discarded draft. ADR-074
had already decided that a refusal does not return the fee.

## Decision

1. **No refunds.** Removed: the officer's action, the permission `payments.refund`, the two jobs, the provider call in the
   payment port, the business contract, the operator service and the simulator, the payment statuses, and the columns in the
   reports, statements and the treasury export. Web and app say "not refundable" before each payment.
2. **Money taken in error** (a double charge, a technical fault) is returned by the country's payment provider, outside VNTI.
   Ahmad: "this will be handeled by the payment provider later". A provider's refund event is kept and audited
   (`payment.event-ignored`), and a second payment of the same checkout is audited (`payment.repeated`); neither changes the
   payment or the case.
3. **Disputes and chargebacks stay.** The cardholder's bank starts them, not VNTI.
4. **A payment after a discard.** The payment page can still be open in another tab when the traveller discards the draft.
   The country that was paid tells the traveller's service (`StatusChangedV1.PaidAfterDiscard`):
   - No other application: the application is open again, as paid, and work starts. When the country had already closed it,
     the service asks to reopen it (`Application.Reinstate.v1`, permission `exchange.applications`).
   - Another application exists: the discarded one stays closed. The settlement report names the payment
     (`paid-after-discard`) for a finance officer.
   - The traveller gets an e-mail in both cases.
5. **Past refunds.** The fee ledgers are append-only: earlier refund rows stay and count in the net amount, but have no column.
   A payment that was refunded shows as paid. No row of the demo data is affected.

## Consequences

- Node migration 0060 and operator migration 0002: no reset. The columns `refunded_amount`, `refund_requested_amount`,
  `member_share_refunded_at` and `operator_payment.refunded` stay in the database and are not used.
- The treasury export loses the column `refunded`: a treasury that imports the CSV by position must change its import.
- `RefundRequest` is gone from the business contract; field 6 of `PaymentRecord` is reserved. The country's business host and
  its node are deployed together.
- A country approved first under the withdrawn single payment (ADR-049) and later granting on reconsideration forwards the
  other applications as paid, because their share was never returned.
- Whether a country's consumer law or its card contract obliges it to return a duplicate charge was not checked. It is for
  each country and its provider before go-live (O65).
- A case granted automatically in the moment between the payment and the discard, while the traveller already has another
  application, stays granted at that country.

## Alternatives considered

- **Hide the refund button only**: the jobs would still have returned money.
- **Keep the money and leave the application closed**: the traveller pays for nothing.
- **Refuse a payment after the discard**: the provider has already taken the money when VNTI hears of it. Cancelling the
  checkout at the provider narrows the case and can be added with a real provider; it does not remove it.
