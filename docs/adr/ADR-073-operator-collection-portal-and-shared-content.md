# ADR-073: Pay before review, operator collection per country, operator portal and shared content

- Status: Accepted for implementation (Ahmad, 22 December 2026: 05:18 UTC "before it review, however also we need a
  centralized payment also, that will collect all the fees assuming my company will collect it and then we will make
  the settlement and for demo purpose i will have a settings key for that"; 05:21 UTC "also it should contain a content
  management, and all the things i can modify in the home page, not the country specific portal"; 05:22 UTC asked for a
  business check first; 05:23 UTC "ADR first, then build one PR")
- Amended by: ADR-084 (no refunds: nothing here about refunds applies any more; chargebacks stay)
- Date: 22 December 2026
- Amends: ADR-032 A.2 (each country its own merchant, no shared payment service), ADR-049 decision 4 (single payment)
- Related: ADR-031 (no Hub), ADR-036 (hosted demo), ADR-040 (fees), ADR-053 (one service per country)

## Context

Since ADR-032 every country is its own merchant: the destination node opens the checkout through its own payment
integration, and the operator's platform fee line is only "verifiable, not collectable" (the country pays the
operator from a signed statement). ADR-049 added "single payment": the first approving country collects every
destination's fee and owes each its share, which needs a settlement agreement between every pair of members.

Ahmad asked for two changes. First, each destination collects its own fee before it reviews, so no country holds
another country's money. Second, his company must be able to collect all fees centrally and settle with each country,
switched on by a setting for the demo. He also asked for content management of the shared traveller home page, run by
his company, separate from each country's own pre-clearance content.

The business check sent before this ADR (22 December 05:24 UTC) found no conflict with the contract-revenue base case
and noted that central collection makes the platform fee collectable (investment review, change 1). It reverses
ADR-032 A.2 and adds adoption and regulatory risk, so central collection is an option per country, not a replacement.

## Decision

### 1. Each destination charges before its review

1. A destination's fee stays due at submission (FeeDue `submission`, the default): the case waits in AwaitingPayment
   and its workflow does not start until the traveller has paid that country. A Payment step later in the workflow is
   still allowed for a country that wants it.
2. A country that refuses after review keeps its fee. The traveller is told before paying (existing consent text).
3. "Single payment" (ADR-049 decision 4) is withdrawn: Country settings no longer offer it, saving it is refused, and
   the Jamaica seed changes to per-country payment. The engine code that reads already submitted single-payment
   applications stays until the next data reset (assumption A368).
4. The home country's approval of its citizen's application is the profile approval (ADR-049); it charges its own
   fee, which may be zero.

### 2. Collection mode per country

1. Each node has `Payments:Collection`: `country` (default, ADR-032 as before) or `operator`.
2. In `operator` mode the node's payment port is the operator payment service instead of the country's integration.
   Nothing else in the node changes: it opens one order per application, prices it with the same calculator, and
   receives the same signed payment webhooks.
3. The local and hosted stacks set the default for every node from `VNTI_PAYMENT_COLLECTION` (the demo key Ahmad
   asked for). A single country can differ by setting `Payments__Collection` on its node.

### 3. Operator payment service (`Vnti.Api.Operator`, database `vnti_operator`)

1. A new deployment role `operator` with its own store (`StoreKind.Operator`, migrations `Migrations/Operator`), run by
   the operator, not by any country.
2. Node to operator: each country has one shared secret with the operator (`Payments:WebhookSecret` on the node,
   `Operator:Countries:<CC>:Secret` on the operator). The node signs its calls with it (HMAC-SHA256 over timestamp and
   body, the scheme the node already uses for provider webhooks); the operator signs the webhooks it forwards to the
   node with the same secret, so the node's webhook check is unchanged.
3. The operator opens the checkout at its own payment provider (the simulator's SimPay with merchant `operator` in the
   demo), records the payment, receives the provider's webhooks, and forwards them to the node. Refunds and the node's
   reconciliation calls go through the operator to the provider.
4. Each payment carries the node's fee lines (code, recipient government or platform, account code, amount, tax). The
   operator's ledger therefore knows, per country, what was collected for the government and what is the platform's.
5. The operator holds no traveller profile data: country, node order id, application number, amounts, lines, status
   and provider references only. Card and payer details stay with the payment provider.

### 4. Settlement

1. For a country and period the operator computes a statement: government lines collected, refunded and charged back,
   net owed to the country, the platform lines kept by the operator, and the tax included. The statement has a
   SHA-256 digest so both sides can quote the same document.
2. A finance user records the transfer to the country (reference, date, amount); the statement is then settled. A
   statement cannot be recorded twice, and a payment counts in one statement only.
3. The country checks the statement against its own Settlement page, where the same orders appear as collected.
4. Production recommendation, not built: a licensed provider with split payouts, so each share goes from the provider
   straight to the country's account and the operator never holds the float; settlement then becomes reconciliation.

### 5. Operator portal (`Vnti.Web.Operator`)

1. A SvelteKit portal with the same design kit (`@vnti/ui`) and its own BFF and sign-in, talking only to
   `Vnti.Api.Operator`.
2. Pages: Overview (totals per country), Payments (filter by country, status, period), Settlement (statements per
   country and period, record a transfer), Content (shared traveller home page), Countries (collection mode and
   connection state per country, read only).
3. Roles: `operator-admin` (everything), `operator-finance` (payments and settlement), `operator-content` (content).
   Accounts are seeded for the demo; account management, MFA and dual control are not built (O43).

### 6. Shared content for the traveller home page

1. The operator edits the shared home page sections: hero (title, subtitle), how it works (steps), questions and
   answers, notices, and the potential-countries data (the JSON that is a file in code today). Text is language-keyed
   (English required, any other language optional), as in service content.
2. Publishing creates a new version. The published bundle is served signed (JWS, ES256) with the operator content
   key; every home service pins the public key (`Operator:ContentKeyPath`), fetches the bundle on a schedule, verifies
   it and keeps the latest verified copy in its own database.
3. The traveller portal's home page and potential-countries page show the home service's copy and fall back to the
   built-in text when there is none. Each country's own pre-clearance content stays in its government portal.
4. A country can hide shared sections and add its own notice (`Home:SharedContent:HiddenSections`,
   `Home:SharedContent:Notice`), because in production that portal belongs to its government.
5. The mobile app does not show shared content yet (O44).

### 7. Conditions before a real launch (not technical)

1. Each government authorises the operator in writing to collect its fees, where its public-finance law allows it.
2. The operator holds the payment or money-transfer licensing each collecting jurisdiction requires, with AML, refund
   and chargeback handling, or uses a licensed split-payout provider (4.4).
3. Each government agrees which shared content its traveller portal shows.

These are business conclusions, not legal advice; each needs confirmation in the country concerned.

## Consequences

- ADR-032 A.2 becomes the default, not the only model. The platform fee becomes collectable at source for countries in
  operator mode; for countries in country mode the signed platform statement stays as before.
- There is now one central service again, but only for money and shared content: it never sees a traveller profile,
  so "no central traveller data" still holds.
- Settlement between countries disappears: each destination collects its own fee, either itself or through the
  operator.
- The operator becomes a party to every payment in operator mode: its availability affects checkout for those countries.

Details are assumptions A368 to A376 and open items O43 to O45 in docs/handover/assumptions-and-open-items.md.
