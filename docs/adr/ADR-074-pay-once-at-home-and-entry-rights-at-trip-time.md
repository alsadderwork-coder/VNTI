# ADR-074: Pay once at home, all members pre-clear, entry rights bought at trip time

- Status: Accepted and built (Ahmad, 22 December 2026: 08:14 UTC described the model and asked "is it better or not ?";
  08:19 UTC "VNTI call to the country's own eVisa system, and for the application after all the card printed available
  countries will be only the countries who approve the application"; 08:31 UTC "agreed , you can go ahead based on
  that"; 08:36 UTC main and sub status, confirmed 08:37 UTC "yes"). Built in the PR after PR 56.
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
3. For testing only, the software keeps a destination pre-clearance fee: a destination service may still carry fee
   lines, charged by that destination before its review exactly as ADR-073 built it (its own checkout, its own
   collection mode). One demo destination keeps such a fee (TT, TTD 200); every other seeded destination service has
   paymentRequired false and no fee lines (Ahmad, 08:22 UTC: "keep 1 destenation with fee only for testing").
4. The fee is not refunded when the home country or any destination refuses (shown before payment).

### 2. All members by default, the traveller may untick

1. Every member country that accepts the traveller's nationality (ADR-061 rules unchanged) is ticked by default on
   the consent screen before payment; the traveller may untick individual countries. After the home approval the
   application goes to each ticked country (Ahmad, 08:24 UTC: "send to all members by default, but let the traveller
   untick individual countries on the consent screen before paying").
2. Each destination receives only the fields its service asks for (unchanged). The consent lists the ticked countries.
   An unticked country can be added later as an amendment (ADR-051), with no new home fee (Ahmad, 08:24 UTC).
3. Each destination decides independently, with its own workflow and risk matrix (unchanged).
4. While some destinations have not decided, the application's sub status is "partially approved". When every
   destination has decided, the card is released and the traveller can print it; it lists only the countries that
   approved (Ahmad, 08:22 UTC). The card was already released only when the application completes (ADR-049).
5. Main status and sub status (Ahmad, 08:36 UTC, confirmed 08:37 UTC "yes"):

   | Situation | Main status | Sub status |
   |---|---|---|
   | Home fee not paid yet | In progress | Awaiting payment |
   | Home (or primary) country reviewing | In progress | Home review |
   | Destinations reviewing, none approved yet | In progress | Under review |
   | A country asked the traveller for something | In progress | Action needed (comes first) |
   | A destination's own fee is due (test fee) | In progress | Awaiting payment |
   | Some approved, others still deciding | In progress | Partially approved |
   | Every destination approved | Completed | Approved |
   | Some approved, some refused | Completed | Partially approved |
   | Home refused, or every destination refused | Completed | Refused |
   | Every approval expired | Completed | Expired |
   | Withdrawn | Completed | Withdrawn |

   A country added by amendment reopens the application (In progress until it decides). A suspended or revoked
   country no longer counts as approved, so Approved can become Partially approved. The sub status is computed from
   the decision lines whenever it is read (SubmissionStatusRules.Progress); nothing new is stored.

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

### 5. As built

What is fixed in code, what each country configures, and what the dynamic workflow sees (told to Ahmad 08:31 UTC):

- Code: the sequence (one home fee, all members by default, entry right before trip clearance), the card rule, the
  status table above and the entry right lifecycle: payment-required, applying, issued, used-up or expired, refused.
- Each country, on its pre-clearance service version (Fees tab, "Entry rights at trip time"): entry types with code,
  name in every content language, nationalities that need it, fee (service currency, owed to the government), entries
  (empty = unlimited), stay days per entry and valid days (empty = until the pre-clearance ends). Home fee lines sit on
  the home approval service. Collection mode stays per country (ADR-073).
- Workflow facts at trip time: trip.entryRight.type, trip.entryRight.entriesLeft (999 = unlimited, 0 = none) and
  trip.entryRight.evisaReference, so a country can branch on them in its trip path.

Flow: the home service offers the destination's entry types for the traveller's nationality on Get clearance; the
traveller picks one; the home service sends EntryRight.Requested.v1 to the destination node (grant permission
ExchangeTrips); the node checks the active pre-clearance and the published types, opens a payment order with the
destination's provider and reports EntryRight.Status.v1 (payment-required with the checkout link). The payment webhook
marks the order paid; a node job calls the national authorisation port (the country's eVisa system, simulated) with
backoff, and reports issued with the eVisa reference. Every border entry linked to the pre-clearance uses one entry;
at the limit the right is used up. Get clearance is refused with entry-right-required while the nationality needs a
right and none is usable. A free entry type (fee 0) goes straight to the eVisa call.

Diagram: /mnt/project-files/VNTI/diagrams/adr-074-jordan-tt-jm-flow.png (home Jordan, TT with no visa fee, JM with a
visa fee), shown to Ahmad 08:2x UTC.

Demo data (synthetic, not Jamaica's real visa policy): JM sells tourist-30 (one entry, 30 days, JMD 15,500) and
business-multi (unlimited entries until the pre-clearance ends, JMD 39,000) to JOR and SYR nationals; member nationals
need none. Each country's home approval carries the application fee it used to charge as a destination (JM JMD 300,
TT TTD 200, JO JOD 20 and so on).

Not built here (recorded in the hand-over list): the mobile app screens for entry rights, a refusal path in the eVisa
simulator (it always issues), a virtual card listing countries approved so far while the application is still in
progress, and a platform fee line on entry rights.

## Open questions for Ahmad

- Q1: Answered 08:20 UTC: no destination vetting fee; reciprocity, each country is paid by its own applicants.
- Q2: Answered 08:22 UTC: "partially approved" until every country decides, then the traveller prints the card with the
  approving countries.
- Q3: Answered 08:22 UTC: no refund.
- Q4: Answered 08:24 UTC: all accepting members ticked by default, the traveller may untick countries before paying;
  an unticked country can be added later as an amendment with no new home fee.
- Q5 to Q10, my defaults agreed 08:31 UTC: TT keeps the test pre-clearance fee and JM gets the trip-time visa fee;
  synthetic visa list (JM needs an entry right for JOR and SYR); JM entry types as in section 5; at card expiry the
  traveller pays home again and destinations vet again (renewal); a refused entry right means no entry right through
  VNTI (the normal visa route outside VNTI remains); the physical card print is part of the home fee (assumption).

## Consequences

- Lower first payment and money tied to real travel. Vetting is paid by reciprocity: a country with few outbound
  applicants and many inbound ones (a small member next to a large one) does more work than its home fee pays for.
  That is a matter for the members' agreement, not for the software.
- By default every member receives every applicant: more officer workload per country, paid by reciprocity (1.2).
- The visa remains a sovereign act of the destination's own system; each country must confirm that a visa applied for
  through VNTI is lawful under its law, and provide an eVisa interface (simulated in the demo).

## Amendment, 22 December 2026: no destination charges at application

Ahmad, 13:33 UTC, after testing PR 58: "we agreed that in the application submit it will not take any fees except the
home profile fees, the country fees will be applied when i add a trip and i want to get pre-clearance, then if the
destination country want to charge me i will pay it there". So:

- TT no longer charges its test fee before its review. Its seed has no application fee and sells a synthetic trip-time
  entry right instead: visitor-90, one entry within 90 days of issue, TTD 200, to JOR and SYR nationals. The demo then
  has two destinations selling entry rights (JM and TT) and none charging at application.
- The option for a destination to charge at application is removed (Ahmad, decision card 14:43 UTC, "Remove it"; was
  open item O49). Publication refuses a destination service (any kind but the home approval) that has fee lines,
  `paymentRequired` true or `feeDue` `workflow`: "a destination service charges nothing at application: remove its
  fees and sell entry types at trip time". A destination case therefore never waits in AwaitingPayment before its
  review, and a destination workflow has no payment step. The government portal's Fees tab on a pre-clearance service
  becomes Entry fees: the currency and the entry types sold at trip time, with no fee lines, payment switch or
  expedited tier. New service creates a free service. The home approval keeps the fee mechanics (fee lines,
  exemptions, account codes, platform fee); it is still set by the seed only. The example products in
  `Vnti.Admin/Data/Examples` lost their application fees. The node's fee quote endpoints stay (unused by the portal).
- 13:36 and 13:37 UTC: every payment, and every other step a real provider hosts, runs on the provider's page and comes
  back: the SimPay checkout after submitting, adding countries or requesting an entry right (entry rights return to the
  trips page), and the SimID Verify hosted capture for the profile's, the guided application's and the trip's identity
  check (SRS 6.28).

