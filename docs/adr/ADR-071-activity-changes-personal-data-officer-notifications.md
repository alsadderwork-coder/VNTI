# ADR-071: Activities: personal data to approved connections, officer notifications, documents asked by the officer, forms for additional information

Status: Accepted for implementation (Ahmad, 21 December 2026 07:12 UTC, and his decision card 07:17 UTC "Build now, one PR"). Details are assumptions A343 to A349.
Date: 21 December 2026
Amends: ADR-038 (HTTP and notification steps), ADR-067 (connections), ADR-068 (activity catalogue), ADR-070

## Context

Ahmad asked for the activities to be explained (SRS section 6.23) and then corrected four of them (21 December 2026 07:12 UTC):

- "http calls can send whatever information including everything, because http activity can be within the internal network, like local CIR, interpol ... etc"
- "notification should be either sent to local user (officer) or the application submitter or both"
- Document: "if yes this should be an action from the officer when officer claims the request"
- "additional information here we could use the forms we already built"

The explanation also found three gaps (open item O42): "Applies to" and "Auto process" were stored but not enforced, and every information step wrote the same fact.

## Decision

1. **HTTP steps may send personal data, but only to a connection approved for it.** Each connection has a new switch, "may receive personal data", set under the same two-person approval as the rest of the connection. A deployment connection sets it in `Workflow:Connections:<name>:PersonalData`. The personal fields are the following:
   - given names, surname and date of birth;
   - passport number, document type, issuing country and passport expiry date;
   - the traveller's answers (`answer.*`).
   A step that sends any of them to a connection without the switch is refused when the service version is submitted, and refused again at run time without calling. Personal data travels only in a POST or PUT body, never in a GET URL. The run log records the names of the personal fields sent, never their values. Conditions never see personal fields.
2. **A Notification step names its recipients**: the traveller (as before), officers, or both. For officers, the step names a role. The officer who has claimed the case is told; if nobody has claimed it, every active officer account holding that role is told, as a main or extra role, up to 200 accounts. Officers read these messages in the government portal: there is a bell in the header with the unread count, and a My notifications page where opening a message marks it read and goes to its case.
3. **Documents are asked for by the officer, not by a workflow activity.** A country can no longer add a Document activity; Document versions published before still run. The officer's "Request information" on a claimed case now takes up to 10 named documents, each required or optional, and optionally a form of Workflow > Forms. The traveller app already shows both (PR 43).
4. **Additional information asks a form of Workflow > Forms.** The form is required, and its question is now the introduction shown above the form. When the activity is submitted, the form must exist in the library.
5. **"Applies to" is enforced.** A country activity placed on the trip path must apply to trips, and one on the application path must apply to applications. Otherwise the service version is refused at submission.
6. **"Auto process" is removed** from the Activities page. It never changed how a step ran.
7. **Each information step keeps its own result.** The step writes `info.<stepId>.result` (passed when answered, failed when the reply period ended). `activity.requestInformation` still holds the latest result. Blocks rename the fact with their step ids.

## Consequences

- Node migration 0055: `workflow_connection_change.personal_data` and the `staff_notification` table.
- New endpoints:
  - `GET /staff-notifications`, `POST /staff-notifications/{id}/read` and `POST /staff-notifications/read`, all with `applications.read`.
  - `GET /information-request-forms`, with `applications.decide`.
- The officer request body gains `documents` and `formCode`.
- Data protection: deciding which internal systems may receive personal data is a country decision made by two administrators. VNTI does not judge whether a given system is lawful to call. That remains with each country (recorded as A343).
