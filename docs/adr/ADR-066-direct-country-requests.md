# ADR-066: Country requests go directly between nodes

Status: Accepted for implementation (Ahmad, 19 December 2026 08:41 to 08:43 UTC, officer portal walkthrough items 13 and 17 to 19). Details are assumptions A303 to A306.
Date: 19 December 2026
Amends: ADR-031 (no hub), the cross-border request flow of section 7.3 of the SRS
Closes: the P0 finding of the APEC audit that the hosting country could read the answers

## Context

A destination could ask another member about a traveller from the case page, with a free-text country code and legal basis. The request went through the traveller's hosting country, which matched the person and relayed the answer, so the hosting country could read what another country said about its citizen.

## Decision

1. Requests are made on the Country requests page (Outgoing tab, "New request"): the application by number, the member country from a list, the purpose, the legal basis from the country's own list (English and Arabic) and the scope. The case page keeps only a link "Requests about this traveller (n)". The Incoming tab lists requests from other members.
2. The requesting node sends `CountryRequest.v1` directly to the provider node. Everything about the person is inside a JWS signed by the requesting node: passport number and issuing country, earlier passport numbers the requester holds, date of birth, purpose, legal basis, scope and optional "extra information requested". The provider acknowledges with its due date.
3. The provider matches the person through its own keyed document lookup (passport number, issuing country and date of birth). No match is answered at once, automatically, as "no record"; a match waits for an officer, who releases or refuses. The answer, with optional "extra information shared", is signed by the provider node and bound to the request, both countries and the purpose.
4. Each country sets a response target in days (default 10). The requester sees the due date; overdue requests are flagged on both sides.
5. Both sides audit the request and the answer.

## Consequences

- Node migration 0046; the home service's routing of requests is removed.
- A provider that never received the person's earlier passport does not find them: matching is exact by design (no name search across countries).
