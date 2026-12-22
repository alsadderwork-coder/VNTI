# ADR-074: Pay once at home, all members pre-clear, entry rights bought at trip time

- Status: Proposed (Ahmad, 22 December 2026: 08:14 UTC described the model and asked "is it better or not ?";
  08:19 UTC "VNTI call to the country's own eVisa system, and for the application after all the card printed available
  countries will be only the countries who approve the application"). Awaiting his review before any code.
- Date: 22 December 2026
- Amends: ADR-073 decision 1 (each destination charges before its review), ADR-063 item 14 (Get clearance per trip)
- Keeps: ADR-073 decisions 2 to 7 (collection mode per country, operator service and portal, shared content),
  ADR-033 R2 (link to the national ETA or eVisa system), ADR-049 home-first approval, ADR-061 residency

## Context

PR 54 (ADR-073) made each destination charge its own fee before it reviews. Ahmad's intended model is different:

1. The traveller pays one fee, for the profile and the application, to the home country (or the residence country,
   ADR-061).
2. Every member country then pre-clears the application. The card lists only the countries that approved.
3. When the traveller decides to travel, for example to TT, the app asks TT's service for that traveller. If the
   traveller's nationality needs a visa for TT, the app shows the visa fee, the traveller pays, VNTI asks TT's own eVisa
   system to issue it, and TT is then listed as usable. No further payment is needed until the service's limits run
   out (single entry, 30 days and so on) or the traveller wants another type (for example business, multiple entry,
   valid until the card expires).

This is close to the APEC Business Travel Card, where the home economy charges one fee and the participating
economies pre-clear (docs/research/abtc-feature-comparison.md, verified there; whether pre-clearing economies also
charge is not stated in any source reached). It is not the same: ABTC replaces a business visa where the destination's
law says so, while here a visa-required nationality still gets a visa from the destination's own system.

## Decision

### 1. One fee, at home

1. The home (or residence) country's service carries the application fee. It is paid once, before the home review,
   with the collection mode of that country (ADR-073 decision 2: its own merchant or the operator).
2. Destinations charge nothing for pre-clearance. Vetting is reciprocal: each country vets the others' applicants and
   is paid by its own citizens and residents through its home fee (Ahmad, 22 December 2026 08:20 UTC: "after all the
   country will also take fees for the application form it own citizen/ resident"). There is no destination vetting
   fee in the base model.
3. For testing only, the software keeps a destination pre-clearance fee: a service may still carry fee lines owed to the
   destination, charged on the home checkout and settled by statement or by the operator. One demo destination keeps
   such a fee (TT); every other seeded destination charges nothing (Ahmad, 08:22 UTC: "keep 1 destenation with fee only
   for testing").
4. The fee is not refunded when the home country or any destination refuses (shown before payment).

### 2. All members by default, the traveller may untick

1. Every member country that accepts the traveller's nationality (ADR-061 rules unchanged) is ticked by default on
   the consent screen before payment; the traveller may untick individual countries. After the home approval the
   application goes to each ticked country (Ahmad, 08:24 UTC: "send to all members by default, but let the traveller
   untick individual countries on the consent screen before paying").
2. Each destination receives only the fields its service asks for (unchanged). The consent lists the ticked countries.
   An unticked country can be added later as an amendment (ADR-051), with no new home fee (Ahmad, 08:24 UTC).
3. Each destination decides independently, with its own workflow and risk matrix (unchanged).
4. While some destinations have not decided, the card's status is "partially approved" and the virtual card shows the
   countries approved so far. When every destination has decided, the traveller can print the card, which lists only
   the countries that approved (Ahmad, 08:22 UTC).

### 3. Entry rights at trip time

1. "Get clearance" (ADR-063 item 14) becomes the trip-time step. The app asks the destination node for the traveller's
   entry rights: the node's service decides, from nationality and the published rules, whether an entry right is
   needed, which types are offered (for example tourist single entry 30 days, business multiple entry until the card
   expires) and the fee of each.
2. When no entry right is needed (visa-free nationality), the trip clearance runs as today.
3. When one is needed, the traveller picks a type and pays the destination's fee, collected by that country or by the
   operator (ADR-073). After payment the node asks the country's own eVisa system to issue the visa through the
   national authorisation port (ADR-033 R2, extended with an "apply" call). The eVisa system's reference is stored on
   the entry right; VNTI never issues the visa itself.
4. An entry right has the type's limits: entries allowed, entries used (border events, as today), days per stay and
   valid until (never beyond the card's expiry or the eVisa system's own expiry). While it has entries left and is
   valid, later trips need no payment. When it runs out, or the traveller wants another type, the app offers a new one.
5. A refusal or failure from the eVisa system does not refund the fee (Ahmad, 08:22 UTC: "no refund now"); the trip
   clearance continues as normal border processing, never a VNTI refusal.

### 4. What changes in the built system

1. Submissions: no destination fee at review; the home draft carries the single fee; the traveller's destination
   picker is replaced by "all accepting members" with the consent list.
2. Services: a destination service gains entry-right types (code, label, nationalities, fee lines, entries, days,
   valid-until rule). The pre-clearance fee of today's seeds moves to the home service or to a default entry-right type.
3. Node: entry rights table, purchase checkout, eVisa apply call with retry (as the national registration pass),
   border entry counting against the entry right.
4. App and traveller portal: card shows approved countries; Get clearance shows entry-right offers and pays.
5. Operator collection (ADR-073) applies to the home fee and to entry-right fees unchanged.

## Open questions for Ahmad

- Q1: Answered 08:20 UTC: no destination vetting fee; reciprocity, each country is paid by its own applicants.
- Q2: Answered 08:22 UTC: "partially approved" until every country decides, then the traveller prints the card with the
  approving countries.
- Q3: Answered 08:22 UTC: no refund.
- Q4: Answered 08:24 UTC: all accepting members ticked by default, the traveller may untick countries before paying;
  an unticked country can be added later as an amendment with no new home fee.

## Consequences

- Lower first payment and money tied to real travel. Vetting is paid by reciprocity: a country with few outbound
  applicants and many inbound ones (a small member next to a large one) does more work than its home fee pays for.
  That is a matter for the members' agreement, not for the software.
- By default every member receives every applicant: more officer workload per country, paid by reciprocity (1.2).
- The visa remains a sovereign act of the destination's own system; each country must confirm that a visa applied for
  through VNTI is lawful under its law, and provide an eVisa interface (simulated in the demo).
