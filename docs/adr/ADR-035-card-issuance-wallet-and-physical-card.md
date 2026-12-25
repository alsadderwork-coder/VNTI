# ADR-035: Card issuance as a workflow step: wallet card and physical card

Status: Accepted for implementation (15 December 2026). Ahmad, 12:39 UTC: "also what i would like to add is printing card simulation service, mock the card from APEC card, wallet card and physical card, you can mock the service for now, but it will be from the flow". The design choices below that he did not spell out are overturnable assumptions (hand-over A88 to A95).
Date: 15 December 2026
Amends: ADR-028 / A46 ("no physical card for the pilot")
Amended by: ADR-082 (25 December 2026): nothing prints by itself; the traveller orders the card with a delivery address
SRS: v2.0

## Context

The APEC Business Travel Card is issued by the traveller's home economy. It is a credit-card-sized, machine-readable card that carries the holder's name, sex, economy, date of birth, expiry date, signature, passport number and photo, and lists on the reverse the economies that have pre-cleared the holder. It is valid for up to five years and is reissued when the passport changes. Since 2021 a virtual card in the ABTC app is "a digital version of the physical ABTC", linked to the ABTC system for real-time status. [V] Sources:
- [APEC, Virtual ABTC FAQs for cardholders](https://www.apec.org/-/media/Files/Groups/BMG/2021/Virtual-ABTC-FAQs-for-Cardholders.pdf). H for the virtual card.
- [Wikipedia, APEC Business Travel Card](https://en.wikipedia.org/wiki/APEC_Business_Travel_Card) for the printed fields. M: secondary, and the split between front and back is not stated there.

VNTI already shows one combined card view of every valid authorisation (ADR-028), and each authorisation stays a credential signed by its own destination. A46 recorded "no physical card for the pilot". Ahmad now asks for both cards, produced by a mocked print service and triggered from the dynamic workflow.

## Decision

1. **Workflow activity `cardIssuance` (destination node).** A country places it in its product workflow, normally after the grant (`autoGrant` and the human task both continue to it).
   - When the application holds an active authorisation, the step sends `Traveller.CardIssuanceRequested.v1` to the traveller's home service: the draft, the destination, the authorisation number and its validity.
   - Without a grant (refused or withdrawn), the step records "skipped".
   - The step never waits and never changes a decision.
   - A human task with a later step now continues the run instead of ending it. A human task followed by `end` behaves as before.
2. **The home service issues the card (like the ABTC home economy).**
   - **One card per traveller and travel document.**
     - Card number `VNTI-<home>-<8 characters>`.
     - Validity: five years, never past the document's expiry.
     - Version 1 at first issue.
     - A new travel document makes a new card and cancels the old one.
   - **Wallet card.** The combined card view (ADR-028) gains the card number, version, validity and status. It always lists every currently valid authorisation.
   - **Physical card.**
     - A home country turns it on with `Programme:PhysicalCard:Enabled` (on in the demo stack).
     - The first card issuance request creates a print order.
     - Later grants do not reprint automatically. The wallet card shows them at once, and the traveller may ask for a reprint, which makes the next card version and supersedes the printed one. This is the ABTC practice of a virtual card that follows status between printings.
3. **Print port `ICardPrintProvider`**, adapter `card-print`.
   - Each country's Business project registers its print bureau. The pilot registers the simulator for every country.
   - **What the bureau receives:** the card number and version, name, date of birth, nationality, home country, the travel document number and expiry, the card's validity, and the destinations with their expiry. It receives no photo, biometrics, answers or financial data (A90).
   - **What it reports back:** `printed`, `dispatched`, `delivered` or `failed`. The home service polls the order (`StatusAsync`) in its scheduled job instead of receiving a callback: a print order moves over days, and polling needs no public endpoint or webhook secret per bureau (A92). An order the bureau could not take stays `Requested` and is retried by the same job.
4. **Card design.**
   - The card follows the ABTC layout: ISO/IEC 7810 ID-1 size. The front carries the holder's details and the back lists the pre-cleared destinations.
   - It uses VNTI's own design and wording ("VNTI Pre-clearance Card"). There is no APEC name, logo or artwork, because the repository is public.
   - The photo area shows a placeholder: VNTI stores no portrait (A91).
   - The physical card is a convenience document. Every destination still decides on its own signed authorisation, checked against the passport.
5. **What a destination sees.** Nothing new: the card is assembled at home from authorisations the destinations already granted.

## Consequences

- The design keeps sovereignty: each destination still signs its own authorisation, and the card only gathers them.
- The step is optional per product. Countries that do not want their grant on a card leave it out of the workflow.
- New home-store tables `traveller_card` and `card_print_order` (Vault migration 0019).
- New simulator endpoints: `POST /print/v1/{country}/orders`, `GET /print/v1/orders/{id}`, the order list at `/print`, a page at `/print/{id}` that shows the printed card, and `POST /print/v1/orders/{id}/complete?status=...`.
- A grant made on reconsideration does not pass through the workflow, so it does not issue a card; the card follows at the next grant or on a reprint request (A95).
- Wire contract `Traveller.CardIssuanceRequested.v1`, node to home.
- In-flight print orders are not affected by a later product version: the order snapshots what was printed.

## Alternatives considered

- **Each destination prints its own card:** several cards per traveller, unlike the ABTC.
- **Reprint on every new grant:** wasteful, and the ABTC does not do it.
- **Card in place of the per-destination credentials:** would merge sovereign decisions into one document (rejected in ADR-028).
