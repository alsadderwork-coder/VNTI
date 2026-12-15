# ADR-041: My trips and the pre-travel check with "consult issuer"

Status: Accepted for implementation (15 December 2026). Ahmad (16:56 UTC) proposed that the mobile app learns of a flight or crossing, asks for verification and tells the traveller whether to travel. After the review below he agreed (16:59 UTC): "we will add it but as an extra step in the workflow we will consult the issuer of that card / record to revalidate the risk assessment", and (17:02 UTC) "implement this in the same PR". Readings he has not confirmed are assumptions A129 to A135.

## Context

- Reading a traveller's mailbox to find bookings needs Gmail's `gmail.readonly` scope, which Google classes as restricted and which needs a security assessment every year (Google Cloud help, "Restricted scopes" and "Security assessment" FAQ, read 15 December 2026). It also collects far more than the purpose needs.
- Advance Passenger Information and PNR flow from carriers to the destination's border authority; interactive API is how that government answers the carrier (ICAO API guidelines and PNR reporting standards page, read 15 December 2026). Neither the home country nor VNTI receives them, so VNTI cannot "call API/PNR" and must not tell a traveller whether they may board.
- The workflow runtime keeps one run per application (ADR-007, ADR-038). A granted application's run has ended.

## Decision

1. **Trips are declared, not harvested.** The traveller adds a trip in the app or portal: destination, mode (air or sea), carrier and service number, arrival date, and optionally a booking reference. The home service stores it with the authorisation it travels under. No mailbox or calendar access is built.
2. **A trip starts a pre-travel check at the destination.** The home service sends `TripDeclaredV1` to the destination node that issued the authorisation. The node first checks its own record: the authorisation is active and valid on the arrival date, the stay fits, and entries are left (ADR-040). Anything short of that answers "action needed" at once, with the reason.
3. **The check is part of the product's workflow.** A workflow may name a `tripEntry` step. When a trip is declared and the application's run has ended, the run is reopened at that step with trip facts (`trip.mode`, `trip.arrivalDate`, `trip.daysToArrival`) and follows the trip path to an `end` step. The path may use activities, policy (the risk re-assessment: a new assessment round), branches, HTTP and notification steps and waits. It may not grant, refuse, open a human task, take payment, issue a card or start a destination identity session; validation refuses such a path. A workflow without `tripEntry` gives only the record check of decision 2.
4. **New activity `consultIssuer`.** The node asks the issuer of the traveller's record, the home service named in the application, whether it still stands: profile active, travel document of the application still active (not replaced, expired or reported), identity evidence not expired, card not revoked. The home answers with a result (`passed`, `failed` or `review`) and reason codes only; no new personal data crosses. The run waits for the system event `issuerAnswered`. The activity result is a fact (`activity.consultIssuer`) that branches and the policy step can read.
5. **Legal basis.** Re-confirming a record before travel is its own purpose. The node's legal-basis register gets `TripReconfirmation`, one instrument per member country. Without one for the traveller's home country, `consultIssuer` makes no call and answers `unavailable`, and the check ends in "action needed". It does not block go-live (A133).
6. **Result.** At the trip path's `end` the node answers `TripCheckResultV1`: `clear` when the record check still passes, `consultIssuer` passed, and no activity result or assessment dimension on the trip path is worse than it was before the trip (a possible match or finding the officer already weighed when granting does not block the trip again); otherwise `actionNeeded` with reason codes. The app and portal say "Your authorisation is valid for this trip" or "Action needed", always with "not a guarantee of entry". Boarding stays the carrier's decision on the destination's interactive API answer.
7. **No fee.** A trip check is not an application and carries no fee line. Trip checks are counted in the node's figures so an operation contract can be priced on volume (A135).

## Consequences

- Vault migration 0023 (`traveller_trip`), Node migration 0030 (`trip_check` with `started_at`, `workflow_instance.trip_check_id`).
- The trip's policy round becomes the case's latest assessment round (A137). A run that fails on the trip path answers "action needed" (`check-unavailable`) and closes again.
- If `consultIssuer` gets no answer in 30 minutes it records `unavailable`.
- Messages `TripDeclaredV1`, `TripCheckResultV1`, `IssuerConsultationRequestV1`, `IssuerConsultationResultV1`.
- The designer marks the trip entry and offers `consultIssuer`; the case page lists trip checks.
- Only one trip check runs at a time per application; a later trip waits as "queued" until the current one ends.
- Not built: dry runs of the trip path (O15), a liveness re-check at trip time (O15), carrier or iAPI integration (never, by design).
