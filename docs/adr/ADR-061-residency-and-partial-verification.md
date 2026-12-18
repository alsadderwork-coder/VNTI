# ADR-061: Residents of member countries, and "partially verified" until a member confirms the person in person

Status: Accepted for implementation (Ahmad, 18 December 2026, 06:54 UTC request, 06:58 UTC "i agree")
Date: 18 December 2026
Deciders: Ahmad (product owner and architect)
Amends: ADR-030 and ADR-034 (vetting bases, first visit), ADR-049 and ADR-051 (who decides first for a citizen of a country that is not a member)

## Context

Ahmad (06:54 UTC): "add also if its from another nationality but user holding a residency from a member country also the application will be forwarded to the residency country , else will go with the current situation for the first country user would like to visit , but the application/card status will be partially verified until the user makes the entry movment and the member country verify this person is the person he claimed to be then the status will be verified by member country as an internal status , becuase some member countries may refuse the entance for only the member countries".

He asked (06:55 UTC) whether this breaks the flow. The answer, which he accepted at 06:58 UTC ("i agree"), set four rules:

1. The residency country hosts the profile and decides first, and only if it accepts citizens of countries that are not members.
2. Its approval cannot outlast the residence permit.
3. If every country the traveller chose refuses partially verified travellers, the traveller is told before paying.
4. Verification in person is a recorded fact, "confirmed in person by country X on date Y", that each country trusts or not. There is no network-wide "verified" flag.

Also agreed: the permit is checked against the residency country's own records (a simulator in the demo); a traveller with residence permits from several members chooses which one handles the application; this ships after the all-countries PR.

Before this ADR: a citizen of a country that is not a member signs up with a member country they visited last (`visited`, ADR-030, no proof asked) or will visit first (`firstVisit`, ADR-034); that country hosts the profile and decides first (ADR-051). A first-time visitor's authorisation carried a first-visit flag that the first recorded entry cleared; each node could refuse first-time visitors through deployment configuration (`Node:Programme:FirstVisit:Accept`).

## Decision

1. **New vetting basis `resident`.** A citizen of a country that is not a member who holds a residence permit issued by a member signs up with that member's traveller service and declares the permit number (the expiry comes from the register). With permits from several members they choose one; the start page says so. The home service checks the permit against its own country's residence permit register through a new adapter (`residence-permits`, port `IResidencePermitRegistry`, gRPC service `ResidencePermits` on the country's Business host): permit number, nationality, date of birth and surname must match a permit that has not expired. The result is kept as evidence (`ResidencePermit`, with the register's expiry date); the permit number is stored encrypted. Not found, mismatched or expired: the declaration is refused with a reason. Register unreachable: the traveller is asked to try again; nothing is stored.
2. **The residency country decides first.** This is the existing rule that the hosting member decides first for a citizen of a country that is not a member (ADR-051 decision 1), applied to the residency country. Its `acceptNonMemberNationals` setting still applies.
3. **Approval capped at the permit.** The package to the residency country carries `applicant.residence` (country and permit expiry); its node caps the authorisation's end date at the end of the permit's last day. Other destinations do not receive the expiry: they see the level `verified` and the evidence summary (`ResidencePermit`, passed, checked by that country), never the permit number.
4. **Verification level, internal.** The home service sends `applicant.verification` in every package: `verified` for its own citizens (`home`) and for residents (`resident`); `partiallyVerified` for `visited` and `firstVisit`. Together with it go the in-person confirmations recorded for the traveller (`applicant.confirmations`: country and date). The traveller never sees the label; officers do (case view, authorisation, border check). The workflow fact `applicant.partiallyVerified` gives a country's own reading (decision 6).
5. **Confirmation in person is a fact.** When a member's border records the first entry on an authorisation marked partially verified, the node clears the mark and tells the traveller's home service (the existing `FirstEntryRecorded` message). The home service records "confirmed in person by X on date Y" (`in_person_confirmation`, one per country). The ADR-034 upgrade (`firstVisit` to `visited` when the entry is to the hosting country) is unchanged. No flag changes the traveller's verification level for the whole network.
6. **Each country decides what it accepts** (portal settings, versioned with dual control, published in the country profile):
   - `acceptPartiallyVerified` (default yes). No: the node does not accept an application from a traveller who is partially verified for it. This replaces deployment setting `Node:Programme:FirstVisit:Accept`.
   - `trustOtherConfirmations` (default yes). Yes: a confirmation by any member counts. No: only its own border's confirmation counts.

   For a destination, a traveller is partially verified unless the package says `verified`, or that destination confirmed them in person, or it trusts other confirmations and any member did. Fast-track lanes for travellers partially verified for it stay a deployment setting, renamed `Node:Programme:PartiallyVerified:FastTrack` (default no).
7. **Told before paying.** The home service works out, from the published country profiles, which chosen countries would refuse the traveller. The apply page lists them before payment with the reason ("needs an in-person check at a member border first"). A submission that names such a country is refused before any payment, and when every chosen country refuses (the deadlock), the message says that no chosen country accepts the application yet and that an entry to a member country that accepts it comes first. The node still checks at intake.
8. **Authorisation mark renamed.** The authorisation's first-visit mark becomes `partially_verified` (Node migration) and is set from rule 6 at grant. Border verification returns `partiallyVerified`; the workflow gets the fact `applicant.partiallyVerified`; the existing `firstVisit` fact and branch condition keep meaning the `firstVisit` basis.

## Consequences

- Residents are treated like the residency country's own vetted travellers for the first decision; their approval ends with the permit.
- A visitor declared without proof (`visited`) is now partially verified like a first-time visitor until a member border confirms them. This is my reading of "else will go with the current situation" (A257).
- A country that refuses partially verified travellers can still accept them after another member's border confirmed them, unless it trusts only its own confirmations.
- If the hosting country itself refuses partially verified travellers, a partially verified traveller it hosts cannot apply at all until confirmed in person; the apply page says so (A260).

## Not built

- A revocation or change feed from the residence permit register: an approval keeps its capped end date even if the permit is cancelled earlier (O33).
- Residence declaration in the mobile app: the web portal is needed for it (O33).
- The simulator's permit register lives in memory with synthetic seeds; permits added on its page are lost when it restarts (A259).
