# ADR-049: Home country approves first, merged documents, single or per-country payment, risk rules, workflow per nationality, card after every decision

Amended by: ADR-082 (25 December 2026): decision 8 no longer has the preference `cardIssue`; the traveller orders the printed card
Status: Accepted for implementation (Ahmad, 17 December 2026, 08:39 UTC; decision card 08:43 UTC "First approving country collects")
Date: 17 December 2026
Deciders: Ahmad (product owner and architect)
Supersedes: ADR-028 decision 2 (destination-direct submission with optional home attestation) for the order of processing. The attestation itself stays.
Amends: ADR-008 (no score), ADR-032 (who collects a fee), ADR-035 (when a card is issued), ADR-040 (documents per destination)

## Context

Ahmad described the flow he expects (17 December 2026, 07:34 UTC):

1. The traveller chooses the countries.
2. The documents add up across those countries.
3. The traveller pays.
4. The home country approves first, after its risk rules run.
5. The application is then forwarded to the other countries, where their risk rules run.
6. Each country accepts or refuses.
7. After every country has decided, the physical and wallet card follow, on request or automatically.

Trunk sent every application straight to each destination (ADR-028 D2). Each destination took its own payment. A card was issued at the first grant. He then asked for the changes below (08:39 UTC).

## Decision

1. **First approver.**
   - When the traveller is a citizen of a member country, that country approves first. Its node receives an application for its *home approval* product. This is a product of kind `homeApproval`, with its own workflow, rules, officers and an optional fee.
   - When the traveller is not a member's citizen (ADR-031 visited, ADR-034 first visit), the traveller names one of the chosen countries as the *primary* country, and its decision on its own application comes first. Only a country whose preference `acceptNonMemberNationals` is on can be primary.
   - The other applications wait at the home service with the status `WaitingForApproval`.
2. **Forwarding.**
   - When the first approver grants, the home service sends the waiting applications to their destinations through the integration path, as before.
   - When it refuses, or does not accept the application, they become `NotForwarded`.
   - When a refusal is later reversed on reconsideration, they are sent then. With a single payment the share collected for them stays with them, so they are sent as paid (amended by ADR-084: nothing is refunded).
   - A home approval issues no authorisation, credential, wallet offer or border record.
3. **Merged documents.**
   - The apply page asks for the union of the documents of the chosen services, merged by requirement code.
   - A merged requirement is required if any service requires it. Its accepted formats are the intersection, and its size limit is the smallest.
   - The traveller uploads each document once. Each destination still receives only the documents its service asks for.
   - Uploads for one destination only still work.
4. **Payment mode.**
   - This is a preference of the first approving country: `perCountry` (as before) or `single`.
   - With `single`, the first approver's checkout carries its own lines plus each forwarded destination's lines, converted into its currency at the rates it sets in its preferences. That country collects them as merchant of record (card 08:43 UTC).
   - The destination receives the package marked as prepaid, with the collector's reference, and opens no checkout. Both ledgers record the amount owed in the destination's own currency.
   - A destination whose currency has no rate is paid separately, as before, and the traveller sees why.
   - On a refusal nothing is refunded (amended by ADR-084; before that the collected destination lines were refunded).
5. **Risk rules (as AMAN's risk matrix).**
   - Each country keeps a matrix in its versioned preferences: criteria on the likelihood or the severity axis, each with a score from 1 to 5 and a condition tree on the application's facts. The level is likelihood times severity, in bands Low, Medium, High and Critical, with thresholds the country sets.
   - The matrix runs when the application arrives and again in a `riskAssessment` workflow step, and the workflow can branch on `risk.level`.
   - The level, its two scores and the criteria that matched are stored on the case and shown to that country's officers only. They never travel to another country or to the traveller. Automation may grant on a low level but never refuses on any level.
   - This replaces ADR-008's "no score" for this country-internal level. Findings per dimension stay as they were.
6. **Workflow per nationality.**
   - A product version can carry workflow variants, each for a list of applicant nationalities (for example Trinidad and Tobago runs a variant for Jamaican citizens, with its own HTTP steps to a system the two countries share).
   - The variant is chosen when the case starts and stored on the workflow instance. It is validated and published with the product version under the same dual control.
7. **Two statuses.**
   - A submission has an *internal* status: `AwaitingPayment`, `AwaitingFirstApproval`, `FirstApprovalRefused`, `AwaitingDestinations`, `Completed`, `Withdrawn`.
   - It also has an *external* status for the traveller: `PaymentRequired`, `InProgress`, `ActionRequired`, `Completed`, `NotApproved`, `Withdrawn`.
   - Both are derived from the drafts by one function and stored with the submission. Officers keep the detailed case status.
8. **Card after every decision.**
   - A destination's `cardIssuance` step no longer issues the card at once. It marks the draft.
   - When every application of the submission has a final status, the home service issues the card with the granted destinations only. It prints the card where the home country prints cards and at least one granted destination asked for it.
   - The card is issued automatically or when the traveller asks, by the home country's preference `cardIssue` (`automatic` or `onRequest`). The wallet offers are shown from the same moment.
9. **Where the preferences live.**
   - `acceptNonMemberNationals`, `paymentMode`, `exchangeRates`, `cardIssue` and the risk matrix are in each country's versioned settings, with dual control.
   - The first four are published to the home services in the country profile.

## Consequences

- Every submission now has a stage in sequence before the destinations. APEC's own review names the home stage as the main source of delay. Countries should set a decision target on their home approval product.
- A country that has not published a home approval product has no home stage: its citizens' applications go to every destination at once, as before. The demo seed publishes one for each of the eight countries.
- The single payment makes one country a collector for others. Settlement uses the ledger lines and statements, not a payment network between governments, and the exchange rates are the collector's own. The demo rates are synthetic.
- The traveller's app and the portals show the new statuses. An older app treats unknown statuses as in progress.
- Assumptions A181 to A190 and open items O24 and O25 record the details.

## Amendment (22 December 2026): single payment withdrawn (ADR-073)

Decision 4 (single payment, first approving country collects for all) is withdrawn: each destination charges its own
fee before its review, either itself or through the operator (ADR-073). Home-first approval and the card after all
decisions are unchanged.

## Amendment (23 December 2026): the home approval may ask for documents (Ahmad)

A `homeApproval` product may list `attachments`, as a destination service does. Until now the product rules refused them.

- The traveller is asked for them with the documents of the chosen countries (decision 3), and a required one blocks the submission.
- The file goes to the home country's officers only. The other countries receive only what their own services ask for.
- A renewal that needs a new home approval sends the earlier file again unless the traveller uploaded a newer one.
- Demo seed: Jordan's home approval requires a bank statement (`bank-statement`). The seed applies to a new database only; an existing one needs a new version of the service, published by two supervisors.
