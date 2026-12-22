# ADR-053: One service, VNTI pre-clearance with multiple entry, in every member country

Status: Accepted for implementation (Ahmad, 17 December 2026, 13:38 UTC)
Date: 17 December 2026
Deciders: Ahmad (product owner and architect)
Amends: ADR-033 (Barbados as a lanes-only participant in the default stack, demo products per country), ADR-040 (several services per country in the demo catalogue)

## Context

Ahmad (13:38 UTC):

> "also for now we will have only one service is the global pre-clearance and multiple entry visa for all the member countries now no need for multiple service and he select the service , we just apply one service as global visa just like APEC"

Before this ADR the seed packs published several services per country (for example JM-VISIT-MULTI, JM-VISA-PTA and JM-TRANSIT for Jamaica, BB-LANES, BB-FFM and BB-VISA for Barbados). The apply page asked the traveller to choose services. Barbados took part as lanes only.

Real ABTC (the reference Ahmad names) is not a visa. It is pre-clearance by each participating economy, recorded on one card, with each economy deciding on its own (docs/research/abtc-feature-comparison.md). VNTI keeps that model: each member country's law gives the authorisation its effect.

## Decision

1. **One service per member country.** Each member country seeds exactly one destination service, code `<CC>-PRECLEARANCE`, named "VNTI pre-clearance, multiple entry". It allows any number of entries during its validity (no entry limit). Validity is 365 days in the demo. Each country keeps its own questions, workflow, fees, maximum stay, accepted travel documents and decision.
2. **The traveller chooses countries, not services.** The apply page (web and mobile) lists one line per member country. The service name is shown once, as context.
3. **Name.** The service is never called a "global visa". Every country decides separately, and the legal effect of a grant follows that country's law. The content says so in English and Arabic ("not a visa unless ... law says so").
4. **Barbados is a full member** in the default stack and Helm values, with BB-PRECLEARANCE.
5. **The earlier products are kept as examples, not seeds.** They live in `Vnti.Admin/Data/Examples/<CC>.ExtraProducts.json`. They are never applied, but they are validated by unit tests and one is published in the integration tests, so the product engine (lookups, choice questions, national register steps, translations, lane enrolment) stays covered. A country can publish any of them from the government portal; the engine is unchanged.
6. **The home approval service** (`<CC>-HOME-APPROVAL`, ADR-049) is unchanged. It is not a destination service, so it is not shown on the apply page.

## Consequences

- The seed files were changed in place. Seed history records a checksum per file and part, so a stack started before this change warns and keeps its old products. Reset the local stack (`docker compose down -v`, delete `Platform/Cloud/secrets`, start again).
- The engine still supports several services per country. If a country publishes more than one, the apply page shows that country's first authorisation service (lane enrolment only when it has nothing else). A screen to choose between them is not built (open item O29).
- Integration tests and the smoke test use the new codes.

Details are assumptions A213 to A218 in docs/handover/assumptions-and-open-items.md.

## Amendment, 22 December 2026: one Pre-clearance page

Requested by Ahmad (05:00 UTC "why do we need the fees and service ?"; 05:03 UTC "yes" to replacing the Services list with one page).

- The service stays: it is the versioned, dual-controlled rulebook a destination publishes (content, questions, documents, fees, validity, entries, workflow) and the copy every home service uses. Only the screens change.
- Workflow > Services becomes Workflow > Pre-clearance (`/preclearance`). It opens the country's service directly: live version summary, all versions, the workflow, and one change action. The editor moves to `/preclearance/{versionId}`; `/services` and `/services/{id}` redirect.
- "New service" leaves Workflows. The guided form appears on the Pre-clearance page only while the country has no service.
- The data model, the node API, clone and package import are unchanged, so a country can still hold several products (A366). The page picks the one to show (A367) and lists any others so nothing is hidden. Bringing a list back later is a screen change.
- SRS 3.14 adds FR-OPS-047 and AT-105.

