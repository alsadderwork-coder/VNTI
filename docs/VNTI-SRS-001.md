# VNTI --- Software Requirements Specification and Implementation Blueprint

**Document ID:** VNTI-SRS-001\
**Version:** 3.37, Fewer words, cities, trips, card, terms and the time to decide (supersedes 3.36; 1.1 archived at docs/archive/VNTI-SRS-001-v1.1.md)\
**Date:** 31 December 2026\
**Status:** Product and technical baseline; AMAN reference-code assessment required before implementation; subject to country agreements and legal validation\
**Audience:** Product owner, solution architect, engineering team,
security team, government stakeholders, and Claude Code\
**Intended implementation assistant:** Claude Code\
**Normative language:** "MUST", "MUST NOT", "SHOULD", "SHOULD NOT", and
"MAY" express requirement priority.

------------------------------------------------------------------------

# Change log

| Version | Date | Approved by | Summary |
|---|---|---|---|
| 1.1 | 14 December 2026 | Ahmad | AMAN-informed implementation baseline |
| 1.2 | 14 December 2026 | Ahmad (decisions of 14 December 2026 on the competitor research in docs/research) | Positioning as a shared multi-country travel authorisation (APEC ABTC concept); multi-destination submission promoted to P0; native mobile app with a standards-based wallet; no ICAO DTC or DTA; ePassport chip verification with government-supplied CSCA/PKD material; one profile per person with Hub face deduplication; per-destination subject identifiers; verifier registry; carrier boarding check; passport binding and re-link; injection and deepfake detection as a KYC provider obligation; provider processing location; in-node sanctions screening; re-screening during validity; SLTD through the destination NCB; traveller disclosure log; optional automated grant; annulment; credential profile; dynamic fee breakdown and expedited processing; convention automapping rule (18.1 rule 13); each country holds its own root of trust (ADR-002) |

| 1.3 | 14 December 2026 | Ahmad (13:31 UTC, with the go-ahead for full implementation) | Consistency pass after the baseline challenge review (reviews/vnti-baseline-challenge-2026-12-14.md). No new product decision: records decisions already taken. MFA, OIDC and national IdP deferral written into FR-ID-002, 7.1, 9.2, 12.1 and 15 (ADR-020); multi-destination wording aligned with FR-APP-015 in 1, 2.3 and 3.3; carrier check availability made measurable (FR-CRE-012); face deduplication made testable and Passive Authentication added at Hub enrolment (FR-ID-012); onboarding activation is mobile-only (7.1, assumed answer to review Q4); acceptance tests AT-016 to AT-021 for the v1.2 P0 requirements; biometric storage row in 19 aligned with ADR-022 |
| 1.4 | 15 December 2026 | Ahmad (07:24 UTC decision "direct + optional home attestation"; 07:25 UTC "you can now apply the new update"). Items he left open follow the recommended options and are recorded as overturnable assumptions A46 to A53 in docs/handover/assumptions-and-open-items.md | ABTC feature alignment (ADR-028, research in docs/research/abtc-feature-comparison.md): optional home-country attestation instead of home sponsorship; combined card view; fees stay per destination; authorisation never outlives the passport, no expiry alignment; select all and priority, no automatic distribution; participation tiers (full, lanes-only); fast-track lane entitlement; optional employer with change review; expiry reminder and one-step renewal; lost-device wallet reset; screen protection in the mobile app. New section 2.5, section 6.17 (FR-PRG-001 to FR-PRG-011), 7.6 step 9, AT-022 to AT-027 |
| 1.5 | 15 December 2026 | Ahmad (08:23 UTC "face deduplication just like APEC, KYC by the country"; 08:26 UTC home country, destination may also vet through the workflow; 08:28 and 08:30 UTC non-member nationals; 08:30 UTC decision card "home country's node calls it") | Home-country KYC and no Hub face gallery (ADR-030, supersedes ADR-022): FR-ID-012, FR-ID-011 continuity check, FR-BIO-005, FR-KYC-002, new FR-KYC-008 to FR-KYC-010, 7.1 activation, AT-017 rewritten, AT-028 to AT-030, sections 12, 19 and governance table |
| 1.6 | 15 December 2026 | Ahmad (08:34 UTC "ignore the hub and go just like APEC, each country will call the other country node for information and validation"; 08:36 UTC "APEC card related to traveller home country, and can be used outside, we can do the same") | No central Hub (ADR-031, supersedes the Hub parts of ADR-002 and ADR-030 decisions 3 and 4): each member country runs a traveller home service for its own nationals (for a non-member national, the member country visited last) next to its National Node; nodes answer the home service that sent the application; publications go to every member listed in a thin signed member directory that holds no traveller data. New section 2.6; FR-ID-012, FR-ID-018, FR-KYC-002, FR-KYC-008, FR-KYC-009, FR-SEC-011, FR-PRG-001, FR-PRG-003, FR-PRG-004, FR-PRG-006, FR-PRG-009, 3.2, 9.3, 10.2, AT-017, AT-023, AT-028, AT-029, AT-031 and section 19 reworded. Assumptions A58 to A63 |
| 1.7 | 15 December 2026 | Ahmad (09:28 UTC "we will take the fee ... all the fees will be from our side ... and we will add our fees also"; "each country will have the ability to assemble, sign and distribute the list of members and their keys ... verify the other countries' keys by integration"; 09:33 UTC "each country has its own merchant ... a business folder ... for each country a project that will handle its own integration services"; agreed key verification by country root) | ADR-032: section 2.6 member directory replaced by member lists each deployment publishes and verifies; new section 2.7 and FR-INT-008 (country integration projects); FR-PAY-001, FR-PAY-008 and FR-PAY-009 amended (country merchant, operator-signed platform fee, signed platform statement). Assumptions A64 to A71 |
| 1.8 | 15 December 2026 | Ahmad (09:48 UTC decision card "Approve R1-R5 and D1"; 09:56 UTC "lets start with actual potential countries like Caribbean 8 countries"; 09:58 UTC "start with all Caribbean countries") | ADR-033: new section 2.8, FR-MKT-001 to FR-MKT-006 (national ID card as travel document, link to the national ETA or eVisa, legal-basis go-live gate, lane enrolment without visa effect, per-country lane recognition) and AT-032 to AT-036; demo countries are the eight Caribbean targets (Jamaica and Trinidad and Tobago replace the earlier synthetic SA and AE). Assumptions A72 to A80 |
| 1.9 | 15 December 2026 | Ahmad (11:10 UTC "okay apply it, but again this should be a step in the dynamic workflow, just like AMAN scanned passport step") | ADR-034: FR-KYC-009 amended (a non-member national who never visited a member may register as a first-time visitor), FR-KYC-010 rewritten (activity `destinationIdentity` with the destination's own provider session, branch condition `firstVisit`), new FR-KYC-011 (lower assurance and upgrade at first entry), AT-037 and AT-038. Assumptions A81 to A87 |
| 2.0 | 15 December 2026 | Ahmad (12:39 UTC "also what i would like to add is printing card simulation service, mock the card from APEC card, wallet card and physical card, you can mock the service for now, but it will be from the flow") | ADR-035: the "no physical card" choice of v1.4 is reversed. Workflow activity `cardIssuance`; the home service issues one card per traveller and travel document (wallet card always, printed card where the home country turns it on), print bureau port with a simulator, reprint on request. Section 2.5 note amended, new FR-PRG-012 to FR-PRG-015, AT-039 and AT-040. Assumptions A88 to A95 |
| 2.1 | 15 December 2026 | Ahmad (15:04 UTC "make it a more latest modern ui/ux ... with animations"; 15:05 UTC "All, following aman workflow design"; 15:07 UTC "integration client with ip white listing"; 15:09 UTC "read aman configuration and user roles and permissions i want to make the same here"; 15:12 UTC "check what you can take from system preferences") | ADR-038 and ADR-039: new FR-ADM-006 to FR-ADM-009 and FR-WFA-001 to FR-WFA-006 (section 8.5), AT-041 to AT-045. Assumptions A105 to A120 |
| 2.2 | 15 December 2026 | Ahmad (16:22 UTC "service setup fees page for each country with fees breakdown and a cms page that will be reflected on the client ... attachments required, fees, number of usage"; 16:23 UTC decision card "Upload with the application") | ADR-040: new FR-DST-007 to FR-DST-010 (service content, fee breakdown, documents uploaded with the application, entry limit) and AT-046 to AT-049. Assumptions A121 to A128, open item O14 |
| 2.3 | 15 December 2026 | Ahmad (16:52 UTC "for the content we could use an html editor and make sure that would not be only for two language it could be more"; 16:59 UTC "we will add it but as an extra step in the workflow we will consult the issuer of that card / record to revalidate the risk assessment"; 17:02 UTC "you can implement this in the same PR") | ADR-040 amendment: FR-DST-007 amended (rich text, any number of languages). ADR-041: new FR-APP-017 to FR-APP-020 (declared trips, trip path, consultIssuer, pre-travel answer) and AT-050 to AT-053. Assumptions A129 to A137, open item O15 |
| 2.4 | 15 December 2026 | Ahmad (17:39 UTC "Go" on the buildable leftovers, production branding, "proper seed data taking in consideration the visa process for each country ... workflow, http request, lookups, messages, translations", emulator and iOS build in one PR) | ADR-042: new FR-DST-011 (choice questions and lookups), FR-NOT-002 amended (any language), FR-APP-021 (trip reminder) and AT-054 to AT-056. O13 and O14 closed, O15 narrowed. Assumptions A138 to A147 |
| 2.5 | 16 December 2026 | Ahmad (16 December 2026: "the integration client ehre should not be like this , it should be like aman , each country give the permession to the other country based on totp credntioal , and can list the integration permession/s based on that but also it will include the white list ip"; design approved with "Yes, build it") | ADR-047: FR-ADM-008 amended (a client is a member country or an outside system, TOTP for both, approval by somebody other than the last editor), new FR-ADM-010 (access between countries), AT-041 amended, new AT-057. ADR-046 (portal design, small screens) changes no requirement. Assumptions A171 to A180, open items O22 and O23 |
| 2.6 | 17 December 2026 | Ahmad (07:34 UTC flow description; 08:39 UTC "let make the attachment merged ... single payment or seperate payment per country ... go to home country for approval first if the home country is registerd if not , let the person chose what is the primary country ... risk rules just like aman should be run on application submit ( and workflow can be assigned from each country ...) ... card should not be printed unless all the countries take discion ... tow status , internal and external"; decision card 08:43 UTC "First approving country collects") | ADR-049: ADR-028 decision 2 superseded for the order of processing. New FR-APP-022 to FR-APP-027 and AT-058 to AT-061. Assumptions A181 to A190, open items O24 and O25 |
| 2.7 | 17 December 2026 | Ahmad (10:07 UTC: the simulation should hold a person's profile with a country and send requests to that country, Jordan suggested; 10:11 UTC: "Jordan as a member country , how ever i need an extra page for jordan only to add person on the database ... and upload the pkd to it to verify the cycle , we can also Syria as a non member for integration") | ADR-050: FR-MKT-006 amended (Jordan as a simulated member, real data only on the owner's local stack). Assumptions A191 to A198, open item O26 |
| 2.8 | 17 December 2026 | Ahmad (10:45 UTC: choose your country first, one profile there; 10:47 UTC: "we will have only one application, and that application could be renewed"; 10:49 UTC agreed to amendments and the rejection rule; 11:05 UTC: "first selection will be choose your nationality ... if user choose another the system will ask the user to select the country he will submit the application to") | ADR-051: FR-APP-028 to FR-APP-031 added (nationality first, one application per traveller, amendments, renewal inside the application, approved-until date); FR-ID-019 added (address and phone, profile documents). Assumptions A199 to A207, open item O27 |
| 2.9 | 17 December 2026 | Ahmad (13:34 UTC: "i think no need for the Operations console it should be within the same goverment portal just with RBAC/ABAC its easier for us and will unify the technology , and for the admin seeding data, database realtionship this is pure technical so it can be there") | ADR-052 (decision card 13:50 UTC "One staff account per country"): FR-ADM-011 added (one government portal per country; citizen profile screens as a permission-controlled section; one staff account per country, accepted by the home service with only the citizen profile permissions); sections 14.3 and 14.4 amended. Assumptions A208 to A212, open item O23 narrowed, O28 added |
| 3.0 | 17 December 2026 | Ahmad (13:38 UTC: "for now we will have only one service is the global pre-clearance and multiple entry visa for all the member countries now no need for multiple service and he select the service") | ADR-053: FR-DST-012 added (one pre-clearance service, multiple entry, per member country; traveller chooses countries; never called a visa unless the country's law gives it that effect). Assumptions A213 to A218, open item O29 |
| 3.1 | 17 December 2026 | Ahmad (15:19 UTC: "Now make sure the system is using RBac/Abac for everything including the integration client You can check how aman user permissions work for your reference Also don't forget the dynamic risk matrix builder like aman must be there") | ADR-055: FR-ADM-012 added (attribute rules on staff accounts and integration clients); FR-APP-025 amended (matrix size, step names, painted cells, criteria placed on a cell, combination method, builder with a live test); AT-062 added. Assumptions A224 to A231, open item O30 |
| 3.2 | 18 December 2026 | Ahmad (05:17 UTC: "each country can set a form for certin nationalities , and can also set a payment every time , when the user wanted to add country to the application"; 05:30 UTC: red stars on required fields, modern controls, errors under the field instead of HTML5 messages, toasts top right, back to the list page after add or edit) | ADR-059: FR-DST-013 and FR-DST-014 added (forms per nationality, payment switch); FR-ADM-013 added (form experience in the portals); AT-063 added. Assumptions A246 to A251, open item O31 |
| 3.3 | 18 December 2026 | Ahmad (06:28 UTC: "lets add them all"; 06:29 UTC: the ten African markets "yes also add them"; decision card 06:31 UTC "Caribbean + Jordan; Africa on a switch"; 06:39 UTC: "add user "Technical Admin" per country ... that will have all the permissions for the country") | ADR-060: FR-MKT-006 amended (nineteen simulated demo members); FR-ADM-014 added (Technical Admin role); AT-064 added. Assumptions A252 to A256, open item O32 |
| 3.4 | 18 December 2026 | Ahmad (06:54 UTC: "if its from another nationality but user holding a residency from a member country also the application will be forwarded to the residency country , else will go with the current situation for the first country user would like to visit , but the application/card status will be partially verified until the user makes the entry movment and the member country verify this person"; 06:58 UTC "i agree" to the four rules) | ADR-061: FR-KYC-009 and FR-KYC-011 amended; FR-KYC-012 added (residents of a member country), FR-KYC-013 added (partially verified, in-person confirmation, per-country acceptance); AT-065 and AT-066 added. Assumptions A257 to A262, open item O33 |
| 3.5 | 18 December 2026 | Ahmad (thread "Explain VNTI pages and business flow", 07:15 to 11:12 UTC, items he asked to add to the plan; 11:12 UTC "start implementing") | ADR-063: new section 6.18 (FR-WLK-001 to FR-WLK-017), FR-FIN-015 amended (financial documents sent as files by default, hosting-country exceptions), acceptance tests AT-067 to AT-074. The agreed behaviour for testers is docs/requirements/VNTI-BRD-001-agreed-behaviour.md. Assumptions A264 to A279, open items O34 to O36 |
| 3.6 | 19 December 2026 | Ahmad (thread "Explain officer portal pages", 18 December 11:49 UTC to 19 December 09:11 UTC, items he asked to add to the plan; 09:11 UTC "start new thread to implement the changes") | ADR-064 to ADR-068: new section 6.19 (FR-OPS-001 to FR-OPS-018), acceptance tests AT-075 to AT-084. Withdrawn: movement compliance FR-MOV-008 to FR-MOV-015 (ADR-064) and the home-country attestation FR-PRG-001 to FR-PRG-003 (ADR-065). Section 7.3 requests go directly between nodes (ADR-066). The agreed behaviour for testers is docs/requirements/VNTI-BRD-002-government-portal.md. Assumptions A280 to A318, open items O37 to O40 |
| 3.7 | 19 December 2026 | Ahmad (12:11 UTC "lets implement these: O37 ... O38 ... O39 ... O40 ... and add it to the SRS/BRD document") | New section 6.20 (FR-OPS-019 to FR-OPS-022), acceptance tests AT-085 to AT-088: the traveller's answer to an information request carries the requested documents and the named form (web and Android app); country requests get a clarification round trip and can be withdrawn before the answer; the unused home-attestation and stay-compliance tables are dropped with their rows (synthetic data only). Assumptions A319 to A328; open items O37 to O40 closed |
| 3.8 | 19 December 2026 | Ahmad (18:48 UTC "should not i have multiple risk matrix and i can use it dynamically in the work flow"; 18:49 UTC "yes and add seed data for simulation risk matrix and reflect it to existing work flow") | ADR-069: new section 6.21 (FR-OPS-023 to FR-OPS-026), acceptance tests AT-089 to AT-091: a library of named, versioned risk matrices per country with dual control; the risk assessment step names one, pinned and copied in at submission; the country settings matrix stays the default; each case records the matrix that produced its level. Seed packs carry demo matrices and choose them by nationality. Assumptions A329 to A336, open item O41 |
| 3.9 | 21 December 2026 | Ahmad (05:33 UTC "reusable blocks ... should be used instead of repeating activities ... remove the color and icon from the workflow activities ... i cannot delete draft workflow ... risk matrix ... not clickable") | ADR-070: new section 6.22 (FR-OPS-027 to FR-OPS-031), acceptance tests AT-092 to AT-094: seeded workflows place reusable blocks; country activities without icon or colour; draft versions of workflows, blocks, activities and risk matrices can be deleted; the Products page is folded into Workflows and Country settings. Assumptions A337 to A342 |
| 3.10 | 21 December 2026 | Ahmad (06:57 UTC "lets start with the activites , can you explain it for me and to add it to the srs document"; 07:12 UTC changes to HTTP, notification, document and additional information; 07:17 UTC card "Build now, one PR") | New section 6.23 explains built-in and country activities, life cycle, use in workflows and a seeded example. ADR-071: personal data only to approved connections, notifications to traveller/officers/both, documents asked by the officer, forms for additional information, "Applies to" enforced, "Auto process" removed, per-step information results (FR-OPS-032 to FR-OPS-039, AT-095 to AT-099); O42 closed; assumptions A343 to A349 |
| 3.11 | 21 December 2026 | Ahmad (10:41 UTC "Should I add Send and Read back sections to the HTTP form? yes / ... another user cannot publish it ... it keeps as a draft") | FR-OPS-040 and FR-OPS-041, AT-100 and AT-101: the Activities page sets the fields an HTTP activity sends and the values it reads back; fields on a GET, duplicate names, and personal data to a connection not approved for it are refused at submission; the page labels Submit and Publish and says the next step on each version. Assumptions A358 to A360 |
| 3.12 | 21 December 2026 | Ahmad (10:45 UTC "in the forms where can i see the Options from lookup values page"; 10:47 UTC "we should change it to match aman page and code base") | ADR-072: new section 6.24, FR-OPS-042 to FR-OPS-046, AT-102 and AT-103: Workflow > Lookups library (items retired not deleted, export and import); forms, choice questions and officer information forms take options from it; a service version copies the active items in when submitted. Assumptions A361 to A364 |
| 3.13 | 21 December 2026 | Ahmad (12:30 UTC "since we have removed the visa(services) concept do we still need this ?"; 12:31 UTC decision card "Remove page, keep Fees tab") | FR-DST-008 amended and AT-104 added: no separate Service fees page now that each country has one service; the breakdown (lines, tax, exemptions, account codes, platform line, standard and expedited totals) is on the service version's Fees tab. ADR-040 amendment. Assumption A365 |
| 3.14 | 22 December 2026 | Ahmad (05:00 UTC "why do we need the fees and service ?"; 05:03 UTC "yes" to one Pre-clearance page) | FR-OPS-047 and AT-105: Workflow > Pre-clearance replaces the Services list; it opens the country's single service and its versions; the guided set-up form appears only while the country has none (no New service button on Workflows). ADR-053 amendment. Assumptions A366, A367 |
| 3.15 | 22 December 2026 | Ahmad (05:15 to 05:23 UTC: each destination collects its own fee before its review; central collection by the operator behind a settings key; operator portal with content management of the shared traveller home page; "ADR first, then build one PR") | Section 6.25, FR-PAY-015 to FR-PAY-019, FR-OPS-048 to FR-OPS-050, AT-106 to AT-109: single payment withdrawn; Payments:Collection country or operator per node; operator payment service, ledger and settlement statements; operator portal; signed shared content pulled by every home service. ADR-073 (amends ADR-032 A.2 and ADR-049 decision 4). Assumptions A368 to A376, open items O43 to O45 |
| 3.16 | 22 December 2026 | Ahmad (08:14 to 08:31 UTC: one fee at home, all members pre-clear by default with untick, entry rights bought at trip time through the destination's own eVisa system, "agreed , you can go ahead"; 08:36 UTC main and sub status, 08:37 UTC "yes") | Section 6.26, FR-PAY-020 to FR-PAY-024, FR-APP-030 to FR-APP-031, AT-110 to AT-114. ADR-074 (amends ADR-073 decision 1 and FR-PAY-015: only a test destination charges before review). FR-OPS-048 amended: operator Overview, Payments and Settlement hidden unless the operator collects (Ahmad 09:29 and 09:49 UTC); FR-APP-024 withdrawn (payment mode and exchange rates removed). Assumptions A377 to A387, open items O46 to O48 |
| 3.17 | 22 December 2026 | Ahmad (11:42 UTC, findings from testing PR 57) | Section 6.27, FR-APP-032 to FR-APP-036: no fee shown while choosing countries, every country ticked by default in the guided flow, employment status in the employer section, one Save for the profile and for the details step, a failed identity verification says which check failed. Assumptions A388 to A392 |
| 3.18 | 22 December 2026 | Ahmad (13:33 UTC: "the country fees will be applied when i add a trip"; 13:36 and 13:37 UTC: redirect to the simulated payment page "to look like real application", "for any thing like this"; 13:37 UTC: one action row for the whole page) | Section 6.28, FR-APP-037 to FR-APP-041, AT-117 to AT-119: no destination charges at application in the demo (TT's test fee becomes a trip-time entry right); payments and identity checks run on the provider's hosted page and return; entry-right payments return to Trips; the profile page has one action row. FR-APP-034 amended. ADR-074 amendment. Assumptions A393 to A399, open item O49 |
| 3.19 | 22 December 2026 | Ahmad (decision card 14:43 UTC: "Remove it", the option for a country to charge a fee at application) | FR-APP-042, AT-120 added; FR-PAY-015 withdrawn; FR-APP-037 and FR-PAY-020 amended. ADR-074 amendment. Assumptions A400 to A402; open item O49 closed |
| 3.20 | 22 December 2026 | Ahmad (14:44 UTC: "prepare the android to use real kyc so if it need sdk put it no simulation for this one on android") | Section 6.29, FR-APP-043 to FR-APP-049, AT-121 to AT-124: the Android app checks identity with a real provider SDK; the live face is compared with the passport chip portrait by the home country; no simulated selfie in the app. FR-APP-039 stays for the web portal. ADR-075. Assumptions A403 to A410, open items O50 to O52 |
| 3.21 | 23 December 2026 | Ahmad (10:00 UTC: Jordan asks for a bank statement, mandatory; 11:40 UTC: hide Add countries when all are in, one action bar on the case page). The single Renew action is a recommendation recorded as assumption A411, open to his no | Section 6.30, FR-APP-050, FR-APP-051, FR-OPS-051, AT-125, AT-126 added; FR-APP-031 amended |
| 3.22 | 23 December 2026 | Ahmad (11 findings before deployment, 23 December 2026, and his answers of 18:49 UTC) | Section 6.31, FR-APP-052 to FR-APP-058, FR-OPS-052, FR-OPS-053, AT-127 to AT-130 added; FR-OPS-051 amended; ADR-076 |
| 3.23 | 24 December 2026 | Ahmad (findings of 24 December 2026) | Section 6.32, FR-APP-059 to FR-APP-063, FR-OPS-054, FR-INT-010, AT-131 to AT-135 added; ADR-077 |
| 3.24 | 24 December 2026 | Ahmad (findings on the Android app, 24 December 2026) | Section 6.33, FR-APP-064 to FR-APP-069, AT-136 to AT-140 added; ADR-078 |
| 3.25 | 25 December 2026 | Ahmad (05:33 and 05:53 UTC: show password, no menu when signed out, the app follows the web flow, 8-character complex passwords for now, passports without a chip go to the reviewer; 05:59 UTC "Start") | Section 6.34, FR-APP-070 to FR-APP-077, AT-141 to AT-146 added; FR-WLK-009 amended; ADR-079 |
| 3.26 | 25 December 2026 | Ahmad (08:05 UTC: the country colours and the Potential countries page in the app) | Section 6.35, FR-APP-078, FR-APP-079, AT-147, AT-148 added; ADR-080 |
| 3.27 | 25 December 2026 | Ahmad (08:17 UTC: go over everything agreed for the traveller portal and make sure the app has it) | Section 6.36, FR-APP-080 to FR-APP-083, AT-149, AT-150 added; ADR-080 decision 6 |
| 3.28 | 25 December 2026 | Ahmad (08:28 and 08:30 UTC) | Section 6.37, FR-APP-084 to FR-APP-088, AT-151 to AT-153 added; ADR-081, ADR-082; automatic printing (ADR-049 decision 8) removed |
| 3.29 | 25 December 2026 | Ahmad (10:16 to 15:36 UTC) | Section 6.38, FR-APP-089 to FR-APP-094, FR-ADM-013, AT-154 to AT-156 added |
| 3.30 | 29 December 2026 | Ahmad (06:19 to 06:33 UTC, "start") | Section 6.39, FR-APP-095 to FR-APP-103, AT-157 to AT-160 added; FR-APP-089 amended (40 seconds); ADR-083 |
| 3.31 | 29 December 2026 | Ahmad (08:31 UTC "lets remove the refund from the system , we dont have refund here"; 08:33 UTC non-refundable, money taken in error handled by the payment provider later; 08:36 UTC start) | Section 6.40, FR-PAY-025 to FR-PAY-027, FR-APP-104, FR-APP-105, AT-161 to AT-163 added; FR-PAY-001, 002, 006, 009, 017 to 019, FR-APP-024 and FR-APP-102 amended; the finance refund route removed; ADR-084. What happens with a payment after a discard is an assumption (A461) |
| 3.32 | 29 December 2026 | Ahmad (09:37 to 09:55 UTC, "now start the implemntation" 09:56 UTC) | Section 6.41, FR-OPS-055, FR-APP-106 to FR-APP-113, AT-164 to AT-168 added; FR-PAY-020 to FR-PAY-024 now follow the trip's identity check; ADR-085 to ADR-088 |
| 3.33 | 29 December 2026 | Ahmad (11:25 to 12:14 UTC, "start" 12:15 UTC) | Section 6.42, FR-APP-114 to FR-APP-119, FR-OPS-056, AT-169 to AT-173 added; FR-OPS-051, FR-OPS-055, FR-AUD-004, FR-APP-112 amended; ADR-089 |
| 3.34 | 30 December 2026 | Ahmad (design agreed 08:01 UTC, "start" 08:04 UTC) | Section 6.43, FR-OPS-057 to FR-OPS-061, AT-174 to AT-178 added; ADR-090 |
| 3.35 | 30 December 2026 | Ahmad (10:57 to 14:09 UTC, "start" 14:11 UTC) | Section 6.44, FR-OPS-062 to FR-OPS-073, FR-APP-120 to FR-APP-129, AT-179 to AT-194 added; FR-ID-002, FR-OPS-009 and AT-080 amended; the risk level of the home country is sent (reverses ADR-049 decision 5); ADR-092 to ADR-096 |
| 3.36 | 31 December 2026 | Ahmad (08:22 to 09:24 UTC, "start" 09:32 UTC) | Section 6.45, FR-OPS-074 to FR-OPS-078, FR-ID-022, FR-APP-130 to FR-APP-133, AT-195 to AT-203 added; FR-ID-016, FR-OPS-057, FR-OPS-058 and FR-OPS-062 amended; ADR-097 |
| 3.37 | 31 December 2026 | Ahmad (11:50 to 14:15 UTC, "agree start" 14:21 UTC) | Section 6.46, FR-OPS-079 to FR-OPS-084, FR-APP-134 to FR-APP-142, AT-204 to AT-216 added; FR-OPS-058 and FR-APP-130 extended; ADR-098 |

Clauses added or changed in 1.2 are marked "(v1.2)", in 1.3 "(v1.3)", in 1.4 "(v1.4)", in 1.5 "(v1.5)", in 1.6 "(v1.6)". Unmarked clauses are unchanged from 1.1.

------------------------------------------------------------------------

# 1. Executive summary

VNTI is a federated, multi-country traveller identity, verification,
destination pre-clearance, and travel-compliance network. It enables a
traveller to establish a reusable identity profile, then submit
independent applications to participating destination countries. Each
destination country configures its own eligibility rules, required
checks, documents, fees, workflows, assessment authority, validity
periods, and final decision.

VNTI is inspired by the operational pattern of the APEC Business Travel
Card (ABTC): a common framework, participating governments,
destination-specific pre-clearance, a digital credential, and a
border-verifiable status. It deliberately differs from ABTC in its
application and data model:

1.  A traveller creates one reusable VNTI profile.
2.  The traveller chooses one or more destination countries in one
    submission; each destination receives its own application
    (FR-APP-015) (v1.3).
3.  Each destination application is a separate legal/business
    transaction.
4.  Each destination charges its own configured application fee,
    independently of other destinations.
5.  Each destination runs its own workflow and makes its own decision.
6.  A country cannot browse another country's applications or national
    records.
7.  Existing evidence may be reused only when it is valid, within
    purpose, legally shareable, and accepted by the destination.
8.  VNTI may maintain a limited central trust/credential layer, but
    national source records remain under national control.
9.  A destination authorisation is not a guarantee of admission. The
    destination retains its sovereign right to make border decisions.

VNTI MUST NOT issue a universal "safe person", "non-threat", or
"globally cleared" designation. It records verified evidence, evidence
quality, destination-specific assessments, and signed authorisations. A
positive result in one country does not bind another country.

The system is designed as a government-grade platform with a modular
architecture, a federated national data model, a configurable workflow
and policy engine, auditable decisions, provider adapters, and a digital
traveller credential. It is not to be implemented initially as dozens of
microservices. The recommended first implementation is a modular
monolith with explicit module boundaries and independently deployable
integration workers where justified.

## 1.1 Product positioning

**Product name:** VNTI\
**Recommended descriptor:** Global Traveller Identity, Verification and
Pre-Clearance Network

Avoid using "Verified Non-Threat Individual" as the product promise. No
system can establish that a person is universally non-threatening. The
platform must communicate bounded facts such as:

-   Identity evidence verified.
-   Biometric verification completed.
-   Financial evidence assessed for a specified application.
-   Travel-compliance history verified for named participating
    jurisdictions and a stated coverage period.
-   Destination X granted a pre-clearance authorisation valid under its
    own conditions.

**Scheme model (v1.2):** VNTI operates as a shared multi-country travel
authorisation scheme, similar in concept to the APEC Business Travel
Card. A traveller holds one profile and may apply to one or several
participating destinations in a single submission. Each destination
assesses, decides and issues its own authorisation, which has the legal
effect (visa, travel authorisation or pre-clearance) that the
destination's own law gives it. VNTI is not a passport and does not
replace one. VNTI does not issue or consume ICAO Digital Travel
Credentials (DTC) or Digital Travel Authorisation (DTA) barcodes in this
release. The traveller channel is a native mobile application
(Android and iOS) with a standards-based wallet, plus a web portal.

## 1.2 Primary product outcomes

-   Reuse valid identity and verification evidence instead of repeatedly
    collecting it.
-   Allow each destination to operate independent application, payment,
    assessment, and authorisation processes.
-   Give participating governments a secure, purpose-limited way to
    request or validate permitted attestations.
-   Preserve national data sovereignty and decision authority.
-   Improve the quality and explainability of traveller assessments.
-   Provide verifiable digital authorisations and status checks.
-   Build an extensible foundation for API/PNR, border movement,
    immigration compliance, financial verification, KYC, and biometric
    integrations.

## 1.3 Relationship to the existing AMAN platform

AMAN is an existing product/codebase available to the development team. It already provides at least authentication/login, a dynamic workflow capability, and a risk-matrix capability. The exact implementation, maturity, extension points, licensing, security posture, and portability of each capability must be established by source-code inspection; this SRS does not assume that every AMAN feature is production-ready or directly reusable.

The VNTI project MUST use AMAN as an architectural, UX, and code-reuse reference. It MUST NOT automatically copy the entire AMAN repository, duplicate existing capabilities without a documented reason, or couple VNTI runtime deployments to AMAN databases/services. The first engineering activity is a structured AMAN capability assessment and reuse decision.

The assessment must classify each relevant AMAN capability as one of:
- **Reuse as-is:** stable, sufficiently generic, secure, tested, and compatible with VNTI requirements.
- **Adapt/extract:** valuable implementation exists but requires decoupling from AMAN domain assumptions or changes for country federation and VNTI governance.
- **Reimplement:** existing capability is tightly coupled, unsuitable, incomplete, or more expensive/risky to adapt than to replace.
- **Reference only:** use its design patterns, UI conventions, or lessons without importing code.

Every reuse decision must be recorded with evidence, dependencies, estimated effort, security implications, ownership/licensing, and an ADR.

------------------------------------------------------------------------

# 2. APEC ABTC research baseline and VNTI design decisions

## 2.1 What ABTC does

The APEC Business Travel Card scheme facilitates short-term business
travel among participating APEC economies. An applicant generally
applies through the home economy. The home economy assesses the
application against its eligibility criteria. If accepted, the
application information is sent to participating economies for their own
pre-clearance assessment. Each destination decides independently whether
to grant pre-clearance. The card displays the economies that granted it.

The ABTC is not a passport. A valid passport remains required. A
destination's pre-clearance does not remove its right to determine who
may travel to, enter, or remain in that economy. Fully participating
economies provide pre-clearance; transitional members have a different
arrangement and do not provide reciprocal pre-clearance. The ABTC is
principally for frequent business travellers and eligible government
officials, not a universal tourist credential.

The current APEC description states a maximum five-year card validity,
with short-term business stays commonly up to 60 or 90 days depending on
the destination. The APEC FAQ states that economies may issue cards with
a maximum validity of five years. Passport replacement can require
renewal or re-linking depending on the issuing economy's rules. The
virtual ABTC provides a digital alternative to the physical card, but
does not fundamentally change the border admission decision.

## 2.2 Operational lessons to carry forward

VNTI SHOULD adopt these ABTC strengths:

-   Destination-by-destination government assessment.
-   A shared framework with independent national authority.
-   A clear status tracker for the applicant.
-   A credential that lists or represents destination-specific
    permissions.
-   Nationally configurable eligibility and application requirements.
-   Independent processing timelines and decisions.
-   Digital credential support.
-   A common operating model and standard exchange protocol.
-   A clear distinction between fast-track facilitation, pre-clearance,
    and actual admission.

VNTI SHOULD address ABTC pain points identified in the 2025 performance
review:

-   Reduce manual handling through configurable workflows and complete
    application packages.
-   Avoid repeated collection of information during renewals and
    destination applications.
-   Make status and pending actions visible.
-   Standardise exchange messages, identifiers, audit fields, and
    operational states.
-   Support secure offline verification of digital credentials where the
    destination authorises it.
-   Make fraud detection, credential revocation, and cyber resilience
    first-class requirements.
-   Provide training and operational reporting for national officers.
-   Keep a consistent relationship between application identifiers,
    credential identifiers, and passport identity references.
-   Support passport changes and identity-document replacement as
    controlled lifecycle events.

## 2.3 Explicit differences between ABTC and VNTI

  ------------------------------------------------------------------------
  Area                    ABTC pattern            VNTI requirement
  ----------------------- ----------------------- ------------------------
  Initial application     Usually submitted       Traveller creates
                          through home economy    reusable VNTI profile;
                                                  destination application
                                                  is initiated directly

  Destination selection   Home application can be Traveller selects one or
                          distributed to          more destinations in one
                          participating economies submission; each becomes
                          for pre-clearance       a separate application
                                                  (FR-APP-015) (v1.3)

  Fees                    Set by each home        Each destination defines
                          economy's national      and collects its own
                          process; fee            application fee
                          arrangements differ     

  Assessment              Each destination        Each destination
                          independently           independently assesses
                          pre-clears              and decides

  Target population       Frequent business       Initially selected
                          travellers and eligible eligible categories;
                          officials               architecture supports
                                                  broader traveller
                                                  categories

  Verification            National checks under   Identity, biometric,
                          economy rules           security, financial,
                                                  KYC, travel and
                                                  compliance evidence, as
                                                  configured per
                                                  destination

  Data access             Shared ABTC scheme      Strict federated access;
                          information             no unrestricted
                                                  passenger search across
                                                  countries

  Movement history        Not the core ABTC       Verified entry/exit and
                          purpose                 immigration compliance
                                                  are core VNTI
                                                  capabilities

  Financial assessment    Not a defining ABTC     Optional,
                          pillar                  destination-configured
                                                  financial capacity and
                                                  reliability assessment

  Credential              Physical and virtual    VNTI digital
                          ABTC                    credential/wallet with
                                                  destination-scoped
                                                  authorisations

  Admission               Destination retains     Destination retains
                          border authority        border authority; VNTI
                                                  pre-clearance is not
                                                  guaranteed admission
  ------------------------------------------------------------------------

**Amendment (v1.2), destination selection:** the traveller may select
one or several destinations in one submission, as with the ABTC home
application. The platform creates one independent application per
selected destination, each with its own application ID, fee, workflow,
assessment, decision and authorisation (FR-APP-015). There is no joint
decision and no single shared fee.

## 2.4 Critical product rule

A Saudi application and a UAE application are separate transactions:

-   Saudi application ID, fee, workflow, evidence requirements,
    assessment, decision, and authorisation are owned by Saudi Arabia.
-   UAE application ID, fee, workflow, evidence requirements,
    assessment, decision, and authorisation are owned by the UAE.
-   The traveller profile is reusable.
-   A Saudi officer cannot open the UAE case.
-   UAE may request a specific permitted attestation from Saudi or
    another participating source only if a valid agreement, purpose, and
    legal basis allow it.
-   No country receives unrestricted access to another country's
    traveller database.
-   (v1.2) A multi-destination submission is a convenience for the
    traveller only. Each resulting application is governed by the rules
    above as if it had been submitted alone.

## 2.5 ABTC feature alignment (v1.4)

Ahmad asked for the full ABTC feature set (15 December 2026). The
comparison is in docs/research/abtc-feature-comparison.md and the
design in ADR-028. Five ABTC rules conflict with earlier VNTI decisions;
they are resolved as follows:

  ------------------------------------------------------------------------
  ABTC rule               Resolution in VNTI
  ----------------------- ------------------------------------------------
  Home economy sponsors   Travellers keep applying directly to
  and pre-vets the        destinations. A participating country MAY attest
  applicant (C1)          its own citizens (home-country attestation);
                          each destination product decides whether it
                          ignores, accepts or requires it (Ahmad, 15
                          December 2026). FR-PRG-001 to FR-PRG-003.

  One card lists all      Each destination keeps signing its own
  economies (C2)          authorisation. The portal and the app show a
                          combined card view built from them; there is no
                          VNTI-signed combined credential. FR-PRG-004.

  One fee, paid to the    Fees stay per destination (FR-PAY-001). A
  home economy (C3)       programme fee is only a platform fee line in
                          products that agree to carry it (FR-PAY-008).

  One expiry for the      Each authorisation keeps its own validity and
  card (C4)               never outlives the passport it is bound to. No
                          alignment across destinations.

  Application goes to     The traveller chooses destinations; a "select
  all members by default  all" control and a per-destination priority
  (C5)                    flag help, but nothing goes to a destination the
                          traveller did not choose. FR-PRG-005.
  ------------------------------------------------------------------------

Features adopted from the ABTC without conflict: participation tiers
including a lanes-only tier (FR-PRG-006), fast-track lane entitlement
(FR-PRG-007), employer details (FR-PRG-008), expiry reminders and
one-step renewal (FR-PRG-009), lost-device wallet reset (FR-PRG-010) and
screen protection in the mobile app (FR-PRG-011).

Not adopted for the pilot: lanes-only countries verifying other countries' credentials at their
border (needs a cross-issuer verifier agreement); programme statistics
for the operator (FR-ADM-005, needs country agreements).

(v2.0) A physical card is now part of the pilot: ADR-035 reverses the
v1.4 choice. The traveller's home service issues the card, like the
ABTC home economy, when a destination's workflow reaches its card
issuance step (FR-PRG-012 to FR-PRG-015).

------------------------------------------------------------------------

## 2.6 Operating model without a central Hub (v1.6)

VNTI has no central Hub and no operator-run traveller store (ADR-031).
The ABTC concept is kept: the authorisation is anchored in the
traveller's home country and used outside it.

-   **Home service.** Each member country runs, next to its National
    Node, a traveller home service for its own nationals: account,
    profile, passports, consent, evidence, the traveller portal and the
    wallet provider for the mobile app. A national of a non-member
    country registers with the member country they visited last
    (FR-KYC-009).
-   **Node to node.** The home service sends each destination
    application straight to the destination's node; the node answers
    that home service only (status, information requests, decisions,
    credentials, disclosure notices) and accepts follow-up messages
    about an application only from the home service that sent it.
    Cross-border evidence requests (7.3) travel through the subject's
    home service, which knows which destinations hold the traveller.
-   **Member lists (v1.7, ADR-032).** Each member's node and home
    service is described by an entry with its public federation keys,
    signed by that country's own root key; no entry holds traveller
    data. There is no single directory owner: every node and home
    service publishes the list of entries it trusts, signed with its own
    key, and pulls and verifies the lists of its peers. An entry is
    accepted only when its country's root is pinned locally, after its
    fingerprint was confirmed with that country out of band, so adding
    a member is each country's own decision. Two different entries
    with the same issue time for one deployment are reported as a
    conflict and the entry in force is kept. The trusted entries are
    the address book for publications (catalogue, country profile,
    carrier policy), which go to every trusted home service.
-   **No operator data.** No party other than the member countries holds
    traveller data. The application publisher keeps only the wallet
    provider certificate authority of the mobile app (ADR-027).
-   **Operator.** The operator publishes the mobile app (wallet
    provider certificate authority) and sets its platform fee per
    country in a schedule signed with the operator root (FR-PAY-008).
    It holds no traveller data and signs no member entry.
-   **Reading rule.** A clause not yet reworded that says "Hub",
    "Platform Hub" or "Traveller Vault" means the traveller's home
    service and its store; "Hub reviewer" means a reviewer of that home
    service.

## 2.7 Country integration projects (v1.7)

Each member country has its own integration services: its payment
merchant and gateway, its civil ID or KYC provider, its screening and
SLTD channels, its border system and its notification channels. They
differ from country to country and are not shared.

**FR-INT-008 (P0) (v1.7):** Each member country's integration adapters
MUST live in that country's own project (`Platform/Business/
Vnti.Business.<CC>`), implementing the provider ports of the core.
A country's node and home service MUST load only their own country's
project; an integration the country has not provided falls back to the
simulator in development and MUST be declared before production
(FR-INT-003). A country project MUST NOT depend on another country's
project, on the hosts or on the federation layer.

## 2.8 Market entry changes (v1.8)

The market assessment for the first target regions found that many
corridors travel on national identity cards, that several target
countries already run a national ETA or eVisa, that no API/PNR law
covers a voluntary facilitation scheme, that some corridors need a
vetted-traveller lane rather than a visa, and that bloc membership does
not by itself give lane access (ADR-033).

**FR-MKT-001 (P1) (v1.8):** A product MUST list the travel documents it
accepts (default passport only). The national identity card (`ID`) is a
travel document type. The traveller MUST choose, per destination, which
active travel document carries the application; the application, the
authorisation, the credential and the border record MUST bind to that
document. The passport remains the document of identity verification.
The MRZ reader MUST accept TD1 (Doc 9303 Part 5) as well as TD3.

**FR-MKT-002 (P1) (v1.8):** A product MAY be linked to the destination's
national ETA or eVisa system. On grant, the node MUST register the
authorisation in that system through the country's integration project
and store the national reference; VNTI MUST NOT issue a second visa for
a linked product. A failed registration MUST be retried without losing
the grant, and verification MUST answer pending until the reference
exists. Revocation MUST flow both ways; the national system's callback
MUST be authenticated.

**FR-MKT-003 (P0) (v1.8):** Each node MUST record its legal basis
(traveller enrolment, retention, cross-border transfer, and a data
exchange instrument for each other member). A node MUST refuse to
publish products while the register is incomplete, and MUST refuse
applications from a home country without an exchange instrument. The
register MUST be visible to the country's administrators.

**FR-MKT-004 (P1) (v1.8):** A product MAY be a lane enrolment: it grants
fast-track lane entitlement only and MUST state that it has no visa
effect in its credential, its verification answer and the traveller's
card. A lanes-only country MAY offer lane enrolment products and takes
applications only for them.

**FR-MKT-005 (P1) (v1.8):** Each country MUST list the member countries
whose lane credentials its own lanes accept. The list is one-directional
and MUST NOT be implied by bloc membership. A credential issued by
another member MUST be accepted for lanes only when its issuer is
listed, it carries fast-track entitlement, it verifies against the
issuer's trust material and its published status is valid. Acceptance
MUST NOT mean authorisation to enter.

**FR-MKT-006 (P1) (v1.8):** The demo and starting countries are the eight
Caribbean targets (Trinidad and Tobago, Jamaica, Barbados, Guyana,
Bahamas, Haiti, Suriname, Belize). Only their names, codes and
currencies are real; every product, fee, legal citation and person in
development MUST be synthetic. (v2.7) Jordan joins them as a simulated
member country (ADR-050). Its simulated civil register MAY hold real
data that the owner of a local stack enters to test their own
passport; such data MUST stay in that stack and MUST NOT be committed,
seeded or used on a hosted or shared environment. (v3.3) The ten African
initial markets (Kenya, Rwanda, Uganda, Ghana, Nigeria, Senegal, Côte
d'Ivoire, Angola, Zambia, South Africa) join as simulated members under
the same rule; the local stack starts the Caribbean countries and Jordan
by default and the African countries with one switch (ADR-060).

# 3. Scope

## 3.1 In scope

- AMAN codebase discovery, capability mapping, and reuse/adaptation decisions.
- Reuse or extraction of the existing AMAN authentication, workflow, risk-matrix, UI, audit, and platform capabilities where they pass the defined assessment.
- A separate VNTI development environment and repository/workspace for Claude Code Cloud, with controlled read access to AMAN as a reference and write access limited to VNTI.

1.  Traveller registration and reusable profile.
2.  Identity document capture and verification.
3.  Biometric enrolment/verification and liveness-provider integration.
4.  Optional external KYC and national KYC integrations.
5.  Security/intelligence source integrations through authorised
    adapters.
6.  Financial document OCR and analysis.
7.  Destination country catalogue and application configuration.
8.  Independent destination applications and application fees.
9.  Payment processing, settlement records, and reconciliation.
10. Dynamic workflow engine.
11. Country policy studio and explainable assessment rules.
12. Human review queues, tasks, escalations, and decision recording.
13. Digital VNTI credential and destination authorisations.
14. Credential verification, suspension, revocation, and expiry.
15. Federated country data sovereignty and secure exchange.
16. API/PNR ingestion and expected movement.
17. National border-control integration and actual movement ingestion.
18. Traveller movement reconciliation and immigration compliance.
19. Travel Compliance Attestations with explicit coverage.
20. Audit, consent, privacy, retention, and data-subject request
    handling.
21. Government, officer, traveller, and platform-administration portals.
22. Integration simulators and demo data for development.
23. Reporting, operational dashboards, monitoring, and alerting.
24. Deployment, CI/CD, security hardening, and operational
    documentation.

## 3.2 Out of scope for initial release

-   Replacing a country's passport, visa, or immigration case-management
    system.
-   Replacing national border admission authority.
-   A global watchlist or a universal "non-threat" score.
-   Direct access to INTERPOL or restricted government systems without
    formal authorisation.
-   Global unrestricted biometric search.
-   Automatic denial based only on an algorithmic risk score.
-   Automatic inference of an immigration violation from a missing exit
    event.
-   Global sharing of raw bank statements or raw biometric templates.
-   A global payments wallet holding government funds without an
    approved settlement model.
-   A fully decentralised blockchain architecture.
-   A public marketplace for confidential intelligence rules.
-   Nationwide production integration before legal, security, and
    data-sharing agreements are signed.

**Clarifications (v1.2):**

-   A destination authorisation issued through VNTI MAY serve as that
    destination's visa or travel authorisation where the destination's
    law gives it that effect. VNTI does not replace the destination's
    visa policy or its border admission authority.
-   Issuance of ICAO DTC or DTA is out of scope.
-   (v1.6) No 1:N biometric search is in scope. Duplicate profiles are
    found by an exact identity lookup within each home service
    (FR-ID-012); the face gallery of v1.2 was dropped in v1.5.

## 3.3 Product phases

**Phase 1 --- Core VNTI pilot** - One platform operator. - Two or three
pilot countries, subject to government agreements. - Traveller profile,
identity verification, destination applications, country fee
configuration, payment sandbox, configurable workflow, officer review,
destination decision, digital credential, audit. - Mock
identity/KYC/security/financial providers. - Federated exchange
simulator. - Country-isolated data access.

**Phase 2 --- Verification and intelligence** - Real KYC provider
adapters. - Biometric provider adapter. - Official and commercial
screening integrations where legally authorised. - Financial OCR and
statement analysis. - Country-specific policy and risk matrix.

**Phase 3 --- Movement and compliance** - API/PNR connectors. - National
border movement connectors. - Event reconciliation. - Stay-duration
calculation. - Travel Compliance Attestation.

**Phase 4 --- Multi-country scale** - Additional national instances. -
National key management and data residency. - Multi-region disaster
recovery. - Credential offline verification. - High-availability and
performance certification. - Additional traveller categories.
(v1.3: multi-destination submission moved to Phase 1, FR-APP-015.)

------------------------------------------------------------------------

# 4. Stakeholders and actors

  -----------------------------------------------------------------------
  Actor                               Responsibilities
  ----------------------------------- -----------------------------------
  Traveller                           Creates profile, provides evidence,
                                      selects destinations, pays
                                      destination fees, manages consent,
                                      views cases and credentials

  Traveller representative            Acts under verified delegation,
                                      guardian, sponsor, or legal
                                      authority

  Home/issuing country authority      May verify national identity or
                                      issue source attestations; does not
                                      automatically own all VNTI
                                      applications

  Destination authority               Defines eligibility, checks, fees,
                                      workflow, assessment and final
                                      pre-clearance decision

  Immigration officer                 Reviews applications and evidence,
                                      requests information, records
                                      findings and decisions within
                                      delegated authority

  Security/intelligence officer       Resolves authorised screening
                                      results and possible matches

  Financial assessment officer        Reviews financial evidence and
                                      exceptions

  Biometric/KYC provider              Performs contracted verification
                                      and returns evidence and confidence
                                      metadata

  Border-control system               Supplies authoritative entry/exit
                                      events under national authority

  Airline/API/PNR source              Supplies passenger and itinerary
                                      data under applicable legal
                                      agreements

  VNTI operator                       Operates shared technology,
                                      exchange services, platform
                                      configuration and support; cannot
                                      override sovereign decisions

  Country administrator               Manages a country's users,
                                      policies, workflows, integrations,
                                      fees and data access

  Platform security administrator     Manages platform-level
                                      infrastructure and security,
                                      without default access to national
                                      case content

  Auditor                             Accesses permitted audit records
                                      under an approved audit mandate

  Payment provider                    Processes payment and returns
                                      transaction status; does not make
                                      immigration decisions
  -----------------------------------------------------------------------

------------------------------------------------------------------------

# 5. Core domain concepts

The implementation MUST keep the following concepts separate.

## 5.1 Traveller Profile

A reusable VNTI profile representing a traveller's account and verified
identity claims. It is not a country application and does not itself
grant travel rights.

Contains: - VNTI internal traveller identifier (random, opaque,
non-semantic). - Account and contact details. - Identity claims and
documents. - Identity verification status. - Biometric verification
references/attestations. - Consent and privacy preferences. - Profile
completeness. - Identity-link history. - Profile status and
risk-independent administrative state.

## 5.2 Identity and identity continuity

A traveller may hold multiple passports or replace a passport. A
passport number MUST NOT be the VNTI global primary key. Identity
continuity must be based on a controlled identity-resolution process
using authoritative document data, biometric evidence where authorised,
and human review for uncertain links.

The system must support: - Multiple travel documents. - Document issue
and expiry dates. - Document replacement and cancellation. -
Previous-document linkage. - Names in multiple scripts. -
Transliteration variants. - Date-of-birth and nationality history where
lawfully maintained. - Identity merge and split operations with dual
control and audit. - Uncertain identity links that remain unresolved
until reviewed.

## 5.3 Evidence

An Evidence record is a source-backed assertion or document used in one
or more assessments.

Evidence metadata MUST include: - Evidence type and category. -
Issuing/source organisation. - Source jurisdiction. - Subject
reference. - Collected/observed timestamp. - Valid-from and valid-until
where applicable. - Purpose and permitted uses. - Legal basis/consent
reference. - Verification method. - Confidence and quality metadata. -
Integrity hash. - Provenance and source reference. - Classification and
sensitivity. - Retention category. - Revocation/correction status.

Evidence is not itself a decision.

## 5.4 Destination Application

A legally and commercially independent request by a traveller to a
specific destination country for a configured travel authorisation or
pre-clearance product.

Each application has: - Destination country. - Application
product/type. - Applicant and travel-document references. - Application
version. - Submitted data snapshot. - Required evidence list. - Fee
quote and payment reference. - Workflow instance. - Policy version. -
Assessment outcomes. - Officer decisions. - Status and timestamps. -
Appeal/reconsideration state.

## 5.5 Destination Authorisation

A destination-issued permission or pre-clearance record. It is
independent from the VNTI profile and from authorisations issued by
other countries.

Contains: - Issuing country. - Authorisation type. - Subject identity
reference. - Linked travel document (exactly one active binding at a time, v1.2). - Validity period. - Entry count
/ multiple-entry rule. - Permitted purpose/category. - Maximum stay or
conditions, if applicable. - Status: active, suspended, revoked,
annulled, expired, superseded, requires re-link (v1.2). Annulled means
the authorisation is treated as void from issue (for example issued on
false information); revoked means it ends from the effective time.
Requires re-link means the bound travel document is no longer valid and
the destination must confirm the replacement document. - Issuing authority. - Signed credential
reference. - Policy and decision references.

## 5.6 VNTI Credential

A digitally verifiable representation of identity assurance and
destination authorisations. The credential must not imply a universal
guarantee of admissibility.

It may include: - VNTI credential identifier. - Subject pseudonymous
identifier. - Credential issuer. - Credential issue/expiry dates. -
Identity assurance level. - Destination authorisation summaries. -
Status/revocation reference. - Issuer signature. - Credential schema
version.

Raw sensitive data should not be embedded unless strictly required.
Prefer signed claims and references.

## 5.7 Assessment dimensions

VNTI uses separate dimensions, not a single universal score:

1.  Identity assurance.
2.  Biometric assurance.
3.  Security and compliance screening.
4.  Financial capacity.
5.  Financial reliability.
6.  Immigration and travel compliance.
7.  Document authenticity and fraud indicators.
8.  Evidence quality and source reliability.

The destination's policy determines which dimensions are required and
how they affect the outcome.

------------------------------------------------------------------------

# 6. Functional requirements

Priority: **P0** required for pilot; **P1** required for controlled
expansion; **P2** future capability.

## 6.1 Identity, account and traveller profile

**FR-ID-001 (P0):** The system MUST allow a traveller to register using
a verified email address or supported national identity provider.

**FR-ID-002 (P0):** The system MUST support MFA for traveller and
officer accounts. Government accounts MUST support stronger
authentication policies, including federated identity and/or
hardware-backed MFA where required.

(v3.35: what a failed sign-in of a traveller says is FR-APP-120.)

Deviation (v1.3, ADR-020): MFA and national identity federation are
deferred for the pilot by decision of the product owner (14 December
2026). The VNTI token service MUST keep an extension point for a second
factor so that MFA can be added without changing token or session
formats. Until then, accounts are protected by password policy, lockout,
rate limiting and network controls. Each pilot country MUST accept this
deviation in writing before go-live.

**FR-ID-003 (P0):** The system MUST create a random VNTI Traveller ID
that is not derived from passport number, national ID, email, or date of
birth.

**FR-ID-004 (P0):** The system MUST capture traveller names, date of
birth, nationality/citizenship, contact details, residence country, and
other fields required by the configured country application.

**FR-ID-005 (P0):** The system MUST support multiple names/scripts and
configurable transliteration fields.

**FR-ID-006 (P0):** The system MUST support multiple identity documents
per traveller, including passport, national identity document, residence
permit, and other configurable document types.

**FR-ID-007 (P0):** The system MUST store document validity, issuing
authority, issuing country, document number in protected form, MRZ/OCR
data, and document-image references.

**FR-ID-008 (P0):** The system MUST support identity verification
through a provider adapter and manual government verification.

**FR-ID-009 (P0):** The system MUST distinguish document capture,
document validation, identity verification, biometric verification, and
government identity attestation.

**FR-ID-010 (P0):** The system MUST support identity document expiry,
replacement, cancellation, and re-linking without silently overwriting
the historical document.

**FR-ID-011 (P1):** The system SHOULD support identity continuity
resolution across passport renewals and changes in nationality/name,
with human review for ambiguous cases.

**FR-ID-012 (P0, amended v1.5):** The system MUST prevent duplicate
profiles without a biometric gallery (ADR-030). One account per e-mail
address, one profile per account, and one profile per active passport
(issuing state and document number) MUST be enforced. An exact match of
surname, given names, date of birth and nationality with another active
profile, compared on keyed lookups only, MUST hold activation for review
by a reviewer of the home service with its own audit (v1.6); it MUST NOT trigger an automatic
merge or refusal. Detecting the same person under passports of different
nationalities is left to the vetting country (FR-KYC-008) and to each
destination; this residual risk is accepted, as in the APEC Business
Travel Card scheme. No VNTI store MAY hold a face gallery or biometric
templates (v1.5, v1.6). The lookup covers one home service; the same
person registering with two members under two nationalities is the
residual risk above.

**FR-ID-013 (P0):** The system MUST support profile correction requests
and preserve before/after audit history.

**FR-ID-014 (P0):** The system MUST allow travellers to view their
profile data and verification status, subject to legal restrictions and
data classification.

**FR-ID-015 (P1; P0 where a pilot destination requires document
authenticity) (v1.2):** For documents with a chip, the system MUST read
the chip through the native mobile application and capture SOD, DG1,
DG2 and the Document Signer certificate as evidence. VNTI MUST perform
Passive Authentication itself and record Active Authentication or Chip
Authentication outcomes separately. "Chip not present", "not readable"
and "not supported" MUST be distinct states and MUST NOT be recorded as
failure.

**FR-ID-016 (P1) (v1.2):** The platform MUST maintain a CSCA trust store,
with certificate revocation lists, populated from ICAO PKD or Master
List material and certificates supplied by participating governments.
Each trust anchor MUST record its source, import date and the person who
put it in use (one person since v3.36, FR-ID-022).
Destinations MUST be able to re-verify chip evidence against the same
trust material.

**FR-ID-017 (P0) (v1.2):** A profile MAY hold several travel documents
over time. Each destination application and authorisation MUST be bound
to exactly one travel document. When that document expires, is
cancelled or is replaced, the authorisation MUST move to "requires
re-link" unless the destination's policy allows automatic transfer; it
MUST NOT silently continue on a document that is no longer valid.

**FR-ID-018 (P0) (v1.2):** Data pushed to a destination and credentials
issued for a destination MUST use a destination-specific pseudonymous
subject identifier. The mapping to the VNTI Traveller ID MUST exist only
in the traveller's home service (v1.6).

**FR-ID-019 (P0) (v2.8):** The profile MUST hold a postal address and a
phone, encrypted, sent only to a country whose service asks for them.
Documents the traveller uploads MUST be kept in the profile by type and
reused by later applications, amendments and renewals; each country
MUST receive its own copy, and the traveller MUST be able to delete a
profile document (ADR-051 decision 6).

## 6.2 Biometric assurance

**FR-BIO-001 (P1):** The system MUST expose a provider-agnostic
biometric verification interface.

**FR-BIO-002 (P1):** The system SHOULD support face, fingerprint, and
iris verification, depending on provider and national law.

**FR-BIO-003 (P1):** The system MUST record liveness/presentation-attack
detection outcome separately from biometric matching outcome.

**FR-BIO-004 (P1):** The system MUST store provider reference IDs,
method, modality, timestamps, quality, confidence, and result; raw
biometric templates MUST remain in an approved biometric system unless a
documented legal and technical design explicitly permits otherwise.

**FR-BIO-005 (P1, amended v1.5):** The system MUST NOT perform
cross-country 1:N biometric search. Any 1:N search a country runs in its
own national system for its own purposes stays inside that country and
is not a VNTI function.

**FR-BIO-006 (P1):** The system MUST support a biometric evidence
expiry/reverification policy per destination.

**FR-BIO-007 (P1):** The system MUST route low-quality, inconclusive, or
suspected spoof results to manual review or a retry workflow rather than
automatically treating them as identity fraud.

**FR-BIO-008 (P1) (v1.2):** Injection attack and deepfake detection is
the responsibility of the KYC or biometric provider. VNTI MUST require
each provider to perform it and to return the outcome separately from
liveness and matching outcomes. Remote capture MUST use the provider's
SDK inside the native mobile application, and the application MUST
present platform app attestation to the provider and to VNTI. A missing
outcome MUST be recorded as "not checked", never as "clear".

## 6.3 KYC integration hub

**FR-KYC-001 (P1):** The system MUST support optional external KYC and
national KYC adapters.

**FR-KYC-002 (P1, amended v1.5):** KYC providers MUST be configurable
by country, application type, traveller category, and workflow step.
Each provider is registered by the country that uses it: on its home
service for activation and continuity checks, on its node for
destination checks (v1.6).

**FR-KYC-003 (P1):** The first implementation MUST provide a mock KYC
adapter and a provider-neutral contract.

**FR-KYC-004 (P1):** The adapter model SHOULD support providers such as
Sumsub, Veriff, Entrust, Jumio, and country-specific identity services,
subject to procurement and legal approval.

**FR-KYC-005 (P1):** KYC results MUST be treated as evidence, not as an
automatic government decision.

**FR-KYC-006 (P1):** Provider timeout, outage, incomplete result, and
callback duplication MUST be handled safely and idempotently.

**FR-KYC-007 (P1) (v1.2):** Each provider registration MUST declare its
processing and storage locations, query and data retention, and
independent assurance evidence (for example presentation attack and
injection attack test reports). Destinations MUST be able to restrict
providers by processing location and minimum assurance.

**FR-KYC-008 (P0) (v1.5):** Identity and biometric verification at
profile activation, and the continuity check of a new passport
(FR-ID-011), MUST be done by the traveller's vetting country: the
participating country of the traveller's nationality. (v1.6) That
country's home service calls its own KYC or biometric system and records
the evidence (outcomes, confidence, method, quality, provider,
processing location and assurance) with the vetting country and basis;
images and templates stay with the provider. For a new passport the
provider also states, from its own records, whether it belongs to the
holder of the previous one. VNTI still runs Passive Authentication on
chip data itself (FR-ID-015).

**FR-KYC-009 (P0) (v1.5, v1.6):** A traveller whose nationality is not a
participating country MUST register with the participating country they
travelled to most recently and declare that it is that country; it acts
as the vetting country under FR-KYC-008. A national of a participating
country MUST register with their own country's home service. No separate proof of the
visit is required: the vetting country's KYC stands for it. (v1.9) A
traveller who has never visited a participating country MAY register
with the participating country they will visit first, declaring a first
visit; their vetting basis is `firstVisit` and destinations verify them
under FR-KYC-010. The evidence MUST record the vetting country and
whether it is the home country, a visited country or a first visit.
(v3.4) A traveller who holds a residence permit from a participating
country registers with that country as a resident (FR-KYC-012).

**FR-KYC-010 (P1) (v1.5, v1.9):** A destination MAY run its own identity
verification on an application as a step of its dynamic workflow, the
`destinationIdentity` activity: the destination's node opens a session
with its own identity provider, the traveller completes the chip read
and the selfie with liveness in that session through a link on the
application, and the provider returns signed outcomes that become the
activity's result (passed, review or failed; an officer decides anything
short of passed). Images and chip data stay with the provider. The
branch condition `firstVisit` lets the destination run it only for
first-time visitors; placed without it, it runs for everyone. The step
cannot run in a parallel branch. (A timeout path, and the conditions
`firstApplication` and `homeVerified` named in v1.5, are not built.)

**FR-KYC-011 (P1) (v1.9):** A first-time visitor has a lower assurance
level. Each destination MUST be able to refuse first-time visitors at
intake and to decide whether they get fast-track lanes (default: no
lanes, no lane enrolment). The authorisation MUST record the first
visit and border verification MUST tell the officer it is the first
arrival. The first entry recorded by the destination's border feed MUST
clear the first-visit flag and, where the traveller's service belongs to
that country, change the traveller's basis to `visited`. (v3.4) The
first-visit mark is superseded by the partially verified mark of
FR-KYC-013; the refusal setting moves from deployment configuration to
the country's settings.

**FR-KYC-012 (P1) (v3.4):** A citizen of a country that is not a
participating country who holds a residence permit from a participating
country MUST be able to register with that country as a resident by
declaring the permit number. The home service MUST check the permit
against that country's residence permit register (number, nationality,
date of birth, surname) and accept it only when valid and not expired,
keeping the number encrypted, the register's expiry and an evidence
record. A traveller with permits from several participating countries
chooses one. The residency country decides first (FR-APP-022) and its
approval MUST NOT last beyond the permit's expiry.

**FR-KYC-013 (P1) (v3.4):** Citizens of participating countries and
residents are verified. Every other traveller is partially verified for
a destination until that destination's border, or another participating
country's border if the destination counts other countries'
confirmations, has confirmed them in person at an entry. The level is
internal: officers see it, the traveller does not. Each confirmation is
kept by the home service as a fact (country and date) and sent with
later applications; there is no network-wide verified flag. Each country
MUST be able to refuse partially verified travellers and to choose
whether other countries' confirmations count. The traveller MUST see,
before paying, which chosen countries will not take the application yet,
and MUST NOT be charged for a submission any chosen country would refuse
on this ground.

## 6.4 Security and intelligence screening

**FR-SEC-001 (P1):** The system MUST support authorised screening
adapters for official sanctions lists, national watchlists,
law-enforcement sources, and approved commercial risk data.

**FR-SEC-002 (P1):** The system MUST distinguish confirmed matches,
possible matches, false positives, stale records, and unresolved
matches.

**FR-SEC-003 (P1):** A possible name/date-of-birth match MUST NOT
automatically produce a denial.

**FR-SEC-004 (P1):** The system MUST preserve source, list version,
match attributes, confidence, timestamp, and officer resolution.

**FR-SEC-005 (P1):** Commercial PEP/adverse-media data MUST be
supplemental and MUST NOT replace official government or legally
designated sources.

**FR-SEC-006 (P1):** The system MUST apply destination-specific rules
and access controls to security information.

**FR-SEC-007 (P1):** The system MUST not expose sensitive source details
to the traveller where disclosure is prohibited; it MUST still provide
legally required notices and review/appeal routes.

**FR-SEC-008 (P1):** Screening source unavailability MUST be represented
as "not checked / unavailable", never as "clear".

**FR-SEC-009 (P1) (v1.2):** Sanctions and watchlist screening MUST run
inside the destination's National Node by default, as a business
activity called from the destination workflow. Screening through an
external provider is allowed only where the destination approves that
provider's declared processing location (FR-KYC-007).

**FR-SEC-010 (P1) (v1.2):** A destination MAY configure re-screening of
active authorisations during their validity. A scheduled trigger MUST
start a new review workflow. A new or changed match MUST create a review
task and MUST NOT automatically suspend, revoke or annul an
authorisation.

**FR-SEC-011 (P1) (v1.2):** A destination MAY configure a lost and stolen
document check (INTERPOL SLTD) through its own National Central Bureau
access, as an adapter in its National Node. A home service MUST NOT
connect to INTERPOL for destination checks (v1.6). Results follow FR-SEC-002 and FR-SEC-008.

## 6.5 Financial capacity and reliability

Financial assessment consists of two distinct dimensions.

**Financial capacity:** whether the traveller can reasonably fund the
declared trip under the destination's rules.

**Financial reliability:** optional, legally permitted information about
financial obligations and repayment history. It is not a proxy for
security or moral character.

**FR-FIN-001 (P1):** The system MUST support financial verification as
optional and configurable by destination policy.

**FR-FIN-002 (P1):** A destination MUST be able to require financial
checks for all applicants, selected categories, or only cases triggered
by a rule.

**FR-FIN-003 (P1):** The system MUST support bank statements, salary
certificates, payslips, tax documents, sponsorship documents, and
approved open-banking evidence.

**FR-FIN-004 (P1):** The Financial Document Intelligence Service MUST
support PDF, scanned PDF, JPEG, and PNG input.

**FR-FIN-005 (P1):** The service MUST classify documents before
extraction.

**FR-FIN-006 (P1):** The service MUST extract structured statement data
including account holder, bank, masked account reference, currency,
statement period, opening balance, transactions, debits, credits,
running balances, and closing balance.

**FR-FIN-007 (P1):** Every extracted field MUST carry confidence and
provenance metadata.

**FR-FIN-008 (P1):** The service MUST validate arithmetic and statement
consistency, including opening balance plus credits minus debits against
closing balance, where statement structure allows.

**FR-FIN-009 (P1):** The service MUST detect duplicate transactions,
missing pages, suspicious date ranges, inconsistent currencies, and
anomalies.

**FR-FIN-010 (P1):** OCR confidence MUST NOT be treated as proof of
document authenticity.

**FR-FIN-011 (P1):** The service SHOULD assess authenticity indicators
including PDF metadata, layout anomalies, image manipulation indicators,
duplicate document hashes, and provider validation where available.

**FR-FIN-012 (P1):** The service SHOULD calculate income regularity,
recurring salary, average/available balance, cash-flow patterns, and
declared-trip affordability where permitted by policy.

**FR-FIN-013 (P1):** Financial reliability checks such as credit bureau
data MUST require explicit destination configuration, lawful purpose,
and any required consent.

**FR-FIN-014 (P1):** Low credit score, lack of credit history, or
ordinary debt MUST NOT be a universal automatic rejection condition.

**FR-FIN-015 (P1):** The system MUST support country-specific data
minimisation so destinations receive only the financial assertions they
are authorised to receive. (v3.5, ADR-063) A destination whose service
takes financial evidence also receives the analysed financial documents
as files, unless the hosting country withholds that document type for
that destination (FR-WLK-016).

**FR-FIN-016 (P1):** The system SHOULD prefer authorised direct
bank/open-banking verification where available, with OCR as a fallback.

## 6.6 Destination catalogue and application marketplace

**FR-DST-001 (P0):** The system MUST provide a public destination
catalogue showing participating countries and available application
products.

**FR-DST-002 (P0):** Each destination MUST configure its own application
types, eligible nationalities, traveller categories, required evidence,
questions, fee, currency, payment rules, SLA target, validity rules,
permitted travel purpose, stay duration, renewal rules, and contact
details.

**FR-DST-003 (P0):** Each destination MUST be able to enable or disable
new applications without affecting other countries.

**FR-DST-004 (P0):** Each destination MUST be able to configure whether
it accepts previously verified evidence from VNTI or requires fresh
verification.

**FR-DST-005 (P0):** The catalogue MUST display whether a destination is
accepting applications, temporarily unavailable, or in pilot mode.

**FR-DST-006 (P1):** The catalogue SHOULD support multiple application
products per destination, such as business visitor, frequent traveller,
professional visitor, or other government-defined category.

**FR-DST-007 (P1) (v2.2, amended v2.3):** Each product version MAY carry
traveller content (summary, who can apply, how to apply, processing
time, questions and answers) in any number of languages, at most twelve,
one of which is the product's default language and is required. Fee
labels and descriptions and document labels follow the same languages.
Sections other than the summary MAY be formatted (headings, lists,
emphasis, quotations, links to https or mailto addresses only). Formatted
content MUST be stored as a structured document, never as HTML, and MUST
be checked against the allowed elements when published by the node and
again when mirrored by each home service. The content MUST be approved
with the version under the same two-person rule and MUST be shown to
travellers from the published catalogue, also before sign-in, in the
traveller's language when present and otherwise in the default language.

**FR-DST-008 (P1) (v2.2):** A destination MUST be able to see the fee
breakdown of each product version: each government line with its
condition, tax included, exempt nationalities and account code, the
platform fee line from the signed schedule, and the standard and
expedited totals. Travellers MUST see the same lines, in their language
where a translation exists, marked as indicative.
(v3.13) The breakdown is shown on the Fees tab of the service version
(Workflow > Services > version); there is no separate fees page.
*(v3.19) Superseded for pre-clearance services by FR-APP-042: they carry no
application fee lines, and the tab is Entry fees (entry types only).*

- **AT-104 (v3.13):** Workflow has no Service fees entry and `/fees` is not found; the Fees tab of the TT pre-clearance version shows each line with its tax, exemptions and account code, the platform line (or why it does not apply), and the standard and expedited totals ("Not offered" when no expedite line exists) (FR-DST-008).

**FR-DST-009 (P1) (v2.2):** A product version MAY list up to eight
documents the traveller uploads when applying, each required or
optional, with accepted types and a maximum size. A submission MUST be
refused while a required document is missing. Documents MUST be sent
only to the destination of that application, kept encrypted at both
ends, and opened only by staff allowed to read applications, with each
opening audited.

**FR-DST-010 (P1) (v2.2):** A product version MAY limit the number of
entries an authorisation allows. Verification MUST report when the
entries are used up, and an entry beyond the limit MUST open a
movement discrepancy.

**FR-DST-011 (P1) (v2.4):** A product version MAY ask choice questions,
each answered from a named list of options (a lookup) that the version
publishes with labels per language. The home service and the node MUST
refuse an answer that is not one of the listed codes, and workflow
conditions MUST compare the code, not the label.

**FR-DST-012 (P1) (v3.0):** For the current phase each member country
MUST publish one destination service, VNTI pre-clearance with multiple
entry, and the traveller portal and app MUST let the traveller choose
member countries rather than services. Each country MUST keep its own
questions, fees, validity, maximum stay and decision. The service MUST
NOT be presented as a visa unless the destination's law gives it that
effect (ADR-053).

**FR-DST-013 (P1) (v3.2):** A country MUST be able to design applicant
forms in a forms library (rows of one to four columns, rows nested two
levels, with headings, text, long text, confirmations, dates and lists
from the service's choices) and name forms in a service by applicant
nationality, with one optional default form. When a traveller adds that
country to the application, the portal MUST show the form for their
nationality and the home and the node MUST refuse missing or invalid
answers. A published service version MUST keep its own copy of each form,
unchanged by later library edits. Officers MUST see the answers with their
labels (ADR-059).

**FR-DST-014 (P1) (v3.2):** A country MUST be able to set a destination
service to take no payment. Such a request MUST be submitted to the
country without a checkout and without a platform fee; otherwise the
traveller pays the service's fees as configured (ADR-059).

## 6.7 Destination applications and workflow

**FR-APP-001 (P0):** A traveller MUST be able to start an application
for one destination without applying to any other destination.

**FR-APP-002 (P0):** Each destination application MUST receive a unique
application ID and independent lifecycle.

**FR-APP-003 (P0):** The application MUST bind to a specific
destination, application product, applicant, and travel document.

**FR-APP-004 (P0):** The system MUST capture an immutable application
submission snapshot, including the form schema and policy/configuration
version.

**FR-APP-005 (P0):** The system MUST reuse existing evidence only when
the destination policy accepts it, the evidence is still valid, the
purpose is permitted, and the necessary consent/legal authority exists.

**FR-APP-006 (P0):** The system MUST identify missing, expired,
insufficient, or non-shareable evidence before submission.

**FR-APP-007 (P0):** The system MUST support draft, submitted,
payment-pending, paid, validation, in-review, awaiting-applicant,
awaiting-external-check, escalated, approved, rejected, withdrawn,
cancelled, and closed states.

**FR-APP-008 (P0):** A destination officer MUST be able to request
additional information with a deadline and an auditable reason.

**FR-APP-009 (P0):** The traveller MUST be able to respond to a request
for information without creating a new application.

**FR-APP-010 (P0):** The system MUST support configurable review stages,
parallel checks, timers, escalations, retries, and manual tasks.

**FR-APP-011 (P0):** Workflow changes MUST be versioned. Existing
applications MUST remain bound to the workflow version under which they
were submitted unless an authorised migration is performed.

**FR-APP-012 (P0):** The system MUST record every state transition,
actor, timestamp, reason, and correlation ID.

**FR-APP-013 (P0):** The destination authority MUST retain final
approval/rejection authority.

**FR-APP-014 (P0):** The system MUST support reconsideration and appeal
processes where configured by destination law.

**FR-APP-015 (P0, amended v1.2):** The system MUST support a
multi-destination submission in which the traveller selects one or more
destinations at once. It MUST create one application per destination,
each with its own application ID, fee and payment order, workflow,
decision and authorisation. A refusal, delay or withdrawal in one
destination MUST NOT affect the others.

**FR-APP-016 (P1) (v1.2):** A destination MAY enable automated grant for
applications where every required check is complete and clear under a
published policy rule. An automated grant MUST be marked as an automated
decision in the record and in the traveller notice. The system MUST NOT
automatically refuse; any non-clear, inconclusive or "not checked"
outcome MUST route to an officer. This rule applies in addition to
FR-POL-008.

**FR-APP-017 (P1) (v2.3):** A traveller MUST be able to declare a trip
under a granted authorisation in the portal and the mobile app: mode
(air, sea or land), arrival date (today to 365 days ahead) and
optionally carrier, service number and booking reference. The system
MUST NOT read the traveller's mailbox or calendar. The booking reference
MUST stay in the traveller's home service; the destination receives the
other fields only.

**FR-APP-018 (P1) (v2.3):** On a declared trip the destination node MUST
first check its own record: an active authorisation valid on the arrival
date with entries left. When the product's workflow names a trip entry,
the application's finished run MUST be reopened there and follow the
trip path to its end. The trip path MUST NOT grant, refuse, open an
officer task, take payment, issue a card or start an identity session;
publication MUST be refused otherwise. One trip check runs at a time per
application; later ones wait.

**FR-APP-019 (P1) (v2.3):** The workflow activity consultIssuer MUST ask
the traveller's home service, as issuer of the record, whether the
profile, the travel document of the application, the identity evidence
and the card still stand on the arrival date. The answer MUST carry a
result (passed, review or failed) and reason codes only. The activity
MUST make no call, and answer unavailable, when the node has no trip
reconfirmation instrument with that country.

**FR-APP-020 (P1) (v2.3):** The destination MUST answer each trip with
"clear" or "action needed" and reason codes. A trip is clear when the
record check passes, the issuer passed, and no check or assessment
dimension on the trip path is worse than at the time of the grant. The
traveller MUST see that the answer is not a guarantee of entry. A trip
check carries no fee and MUST be counted for the destination's reports.

**FR-APP-021 (P2) (v2.4):** The home service SHOULD remind the traveller
a configurable number of days before a declared trip's arrival, once per
trip, with the trip's current answer.

**FR-APP-022 (P0) (v2.6):** A submission to several countries MUST have
one first approver. For a citizen of a member country that has published
a home approval product, it is that country's home approval. For anyone
else, it is the primary country the traveller names among the chosen
countries, and only a country whose preference allows citizens of
non-members may be primary. The other applications MUST wait at the
home service and MUST be sent only after the first approver grants. If
it refuses, does not accept or is withdrawn, they MUST NOT be sent and
the traveller MUST be told. If a refusal is granted on reconsideration,
they MUST be sent then (ADR-049 decisions 1 and 2).

**FR-APP-023 (P0) (v2.6):** The apply page MUST ask once for the union of
the documents of the chosen services, merged by requirement code
(required if any service requires it, accepted formats the intersection,
size limit the smallest). Each destination MUST still receive only the
documents its own service asks for (ADR-049 decision 3).

**FR-APP-024 (P0) (v2.6):** Each country MUST be able to set, under dual
control, whether it collects one payment for every country when it
approves first (single) or each country takes its own (per country), with
its exchange rates. With a single payment, a destination MUST receive the
application marked as prepaid and MUST NOT charge again; the share
collected for countries that never receive the application stays with the
country that collected it (amended v3.31, FR-PAY-025).
*Withdrawn in v3.16 (Ahmad, 22 December 2026 09:49 UTC): the payment mode
setting and the exchange rates are removed from Country settings, the
country profile and the home service; one payment was already withdrawn by
ADR-073. Submissions made in single mode before keep their stored mode.*

**FR-APP-025 (P0) (v2.6):** Each country MUST be able to keep a risk
matrix (criteria on likelihood or severity, each with a condition and a
score, and level bands) that runs when the application arrives and again
in a workflow step. The level MUST stay within that country and MUST NOT
cause an automatic refusal (ADR-049 decision 5).
(v3.1) The country MUST be able to build the matrix in the government
portal: a size of 3 to 5 cells a side, names for the steps, a level per
cell (never lower than a less risky neighbouring cell), criteria placed
on a cell or scoring one axis, each with a category and officer messages
in English and Arabic, and the choice between combining the highest
likelihood and severity or taking the worst single criterion. The
builder MUST offer a test against sample facts that stores nothing.
Changes MUST be activated by a second administrator (ADR-055).

**FR-APP-026 (P1) (v2.6):** A product version MAY carry workflow variants
for lists of applicant nationalities. The variant MUST be chosen when the
case starts and recorded with the case (ADR-049 decision 6).

**FR-APP-027 (P0) (v2.6):** A submission MUST have an internal status for
operations and an external status for the traveller. The card MUST NOT
be issued or printed until every application of the submission has a
final status, and MUST carry the granted countries only; it is issued
automatically or on the traveller's request, by the home country's
preference (ADR-049 decisions 7 and 8).

**FR-APP-028 (P0) (v2.8):** Sign-up MUST start with the traveller's
nationality. A citizen of a member country MUST build the profile in
their own country. A citizen of any other country MUST choose the member
country they apply to, among those that accept citizens of non-members;
that country holds the profile, is part of every application and
decides first (ADR-051 decision 1).

**FR-APP-029 (P0) (v2.8):** A traveller MUST NOT hold more than one open
application. An application is closed when the first approval refused
or did not accept it, when it was withdrawn, or when every country in it
ended without an authorisation. Only then MAY a new application be made
(ADR-051 decision 2).

**FR-APP-030 (P0) (v2.8):** A traveller MUST be able to add countries to
the open application. Only the added countries decide; earlier decisions
MUST NOT change. A country that refused MAY be added again only after its
published waiting period (ADR-051 decision 3).

**FR-APP-031 (P0) (v2.8, amended v3.21):** Renewal MUST happen inside the application,
through one Renew action where the traveller ticks the countries to renew.
It MUST be offered for a country only when its authorisation has expired or
is inside the reminder window (90 days before expiry). The first
approval MUST be asked again only when its validity has passed. The
application MUST show the first approval's validity, never past the
expiry of the travel document it was given for; it MUST NOT change any
document's own expiry (ADR-051 decisions 4 and 5).

## 6.8 Destination-specific fees and payments

**FR-PAY-001 (P0, amended v1.2, v1.7, v3.31):** Every destination MUST configure its
own application fee, currency, taxes, service charges, exemptions,
payment provider and payment timing. The payment
provider is the destination's own merchant and integration (2.7); VNTI
computes every fee line, whatever provider collects it. Fees MUST be
dynamic: a fee is a set of configurable fee lines (for example
government fee, processing fee, expedite fee, tax), each with an amount
rule and a beneficiary, and each able to vary by
product, nationality, traveller category and processing tier, without a
software deployment.

**FR-PAY-002 (P0, amended v3.31):** The traveller MUST see the destination fee,
and that it is not refundable, before payment.

**FR-PAY-003 (P0):** The system MUST create a payment order linked to
exactly one destination application and destination merchant/treasury
configuration.

**FR-PAY-004 (P0):** Payment success MUST be confirmed by a trusted
provider callback or reconciliation query, not by browser redirect
alone.

**FR-PAY-005 (P0):** Payment callbacks MUST be idempotent.

**FR-PAY-006 (P0, amended v3.31):** The system MUST support pending, authorised,
captured, failed, cancelled, disputed, and chargeback states as supported by the provider.

**FR-PAY-007 (P0):** A payment for Saudi Arabia MUST NOT be reused to
pay a UAE application.

**FR-PAY-008 (P0, amended v1.7):** Country government fees and VNTI platform/service
revenue MUST be accounted for separately. The platform fee is set by
the operator per destination country in a schedule signed with the
operator root and verified by the node; the node adds it to the quote
as its own line (recipient platform) when any government line is
charged. A product MUST NOT define a platform line itself.

**FR-PAY-009 (P1, amended v1.7, v3.31):** The platform SHOULD support per-country settlement
reports, taxes, exemptions, chargebacks, reconciliation, and
treasury export. The node MUST be able to issue, for a period, a
statement of the platform lines (collected, charged back,
net, included tax) signed with its federation key, for the country to
settle the operator's share through its own integration.

**FR-PAY-010 (P0):** Payment provider credentials MUST be isolated by
country and stored in a secret manager.

**FR-PAY-011 (P0):** The system MUST NOT store raw card PAN or CVV. Use
hosted checkout/tokenisation from a PCI-compliant payment provider.

**FR-PAY-012 (P0):** Country configuration MUST define whether the fee
is due on submission, after initial validation, or at another stage.

**FR-PAY-013 (P0) (v1.2):** The fee quote shown to the traveller MUST
itemise every fee line, and the accepted quote, including its line
breakdown and configuration version, MUST be stored immutably with the
application.

**FR-PAY-014 (P1) (v1.2):** A destination MAY offer paid expedited
processing as a processing tier with its own fee line and SLA target.
Expedited processing MUST NOT change the assessment rules or the
decision criteria.

## 6.9 Country policy studio and assessment engine

**FR-POL-001 (P0):** Each country MUST be able to configure policy
requirements without a software deployment.

**FR-POL-002 (P0):** Policies MUST support conditions based on
nationality, application type, traveller category, purpose, evidence
state, prior authorisations, and lawful movement/compliance facts.

**FR-POL-003 (P0):** Policies MUST be versioned, effective-dated,
approved, and auditable.

**FR-POL-004 (P0):** The assessment engine MUST distinguish evidence
quality from policy outcome.

**FR-POL-005 (P0):** The system MUST explain which rule produced an
outcome and which evidence supported it.

**FR-POL-006 (P0):** The system MUST support outcomes such as pass,
fail, needs-review, missing-evidence, inconclusive, and not-applicable.

**FR-POL-007 (P0):** The system MUST support hard legal constraints and
discretionary review separately.

**FR-POL-008 (P0):** A risk score MUST NOT automatically reject an
applicant unless the destination has an explicitly authorised and
legally approved rule that permits that outcome. Ambiguous matches MUST
route to review.

**FR-POL-009 (P0):** The system MUST support manual override only for
authorised roles, with mandatory reason and immutable audit.

**FR-POL-010 (P1):** The system SHOULD provide policy simulation using
synthetic cases before publication.

## 6.10 Digital credential and authorisation

**FR-CRE-001 (P0):** The system MUST issue a digital VNTI credential
after the relevant profile and/or destination authorisation conditions
are satisfied.

**FR-CRE-002 (P0):** A destination authorisation MUST be represented
separately from the reusable traveller profile.

**FR-CRE-003 (P0):** The credential MUST identify the issuing authority
and destination scope.

**FR-CRE-004 (P0):** The credential MUST include validity dates and
current status verification information.

**FR-CRE-005 (P0):** The credential MUST be cryptographically signed by
an authorised issuer key.

**FR-CRE-006 (P0, amended v1.2):** The system MUST support credential
suspension, revocation, annulment, expiry, supersession and "requires
re-link". Annulment and revocation MUST be distinct states with distinct
reasons and notices.

**FR-CRE-007 (P0):** The system MUST provide a verification API for
border systems and authorised verifiers.

**FR-CRE-008 (P1, amended v1.2):** The system MUST provide a native
mobile application with a standards-based wallet and SHOULD support
QR/NFC presentation. Issuance MUST follow a standard protocol
(OpenID4VCI) so that other conformant wallets can also hold VNTI
credentials. The credential profile is decided in ADR-009, with SD-JWT
VC for remote presentation, ISO mdoc for proximity presentation,
OpenID4VP for presentation and a Token Status List for status, subject
to the publication status of those specifications at decision time.

**FR-CRE-009 (P1):** The system SHOULD support offline verification
through signed, time-bounded status data or an approved trust list, with
clear stale-status limitations.

**FR-CRE-010 (P0):** A valid VNTI credential MUST NOT be described as a
guarantee of admission or exemption from all border checks.

**FR-CRE-011 (P0) (v1.2):** Every verifier MUST be registered by its
country in the trust registry with an identity, a purpose and an allowed
claim set. Presentations MUST be limited to that claim set, and the
holder MUST be shown the verifier's identity before disclosure.

**FR-CRE-012 (P1) (v1.2):** The system MUST provide a carrier boarding
check: a registered and authenticated carrier submits document data
(MRZ) and the destination, and receives OK or NOT OK for that
destination, answered by the destination's National Node. The response
MUST contain no profile data. Every query MUST be audited. The service
MUST meet an availability target set per destination (not lower than
NFR-AVL-001), and each destination MUST define the fallback that carriers
apply when its node is unavailable. Where the destination already
operates an interactive board or no-board system, VNTI SHOULD publish
authorisation status into that system instead of operating a second
carrier channel (v1.3, assumed answer to review Q7).

**FR-CRE-013 (P0) (v1.2):** The system MUST NOT issue ICAO Digital Travel
Credentials or ICAO DTA barcodes in this release.

## 6.11 Federated national data sovereignty

**FR-FED-001 (P0):** The system MUST enforce country isolation at API,
application service, data access, search, cache, messaging, file
storage, and audit layers.

**FR-FED-002 (P0):** A country user MUST NOT search another country's
traveller records or applications by passport number, name, biometric,
or other identifier.

**FR-FED-003 (P0):** Cross-country data access MUST be initiated by a
specific authorised request linked to an application, purpose, legal
basis, and data scope.

**FR-FED-004 (P0):** The source country MUST decide whether a request is
allowed under its agreements and law.

**FR-FED-005 (P0):** The source country MUST return only the permitted
data or signed attestation.

**FR-FED-006 (P0):** The platform MUST record requester, source, subject
reference, purpose, legal basis, data fields requested, response, and
decision.

**FR-FED-007 (P0):** Raw bank statements, raw biometric templates, and
full national immigration records MUST NOT be shared by default.

**FR-FED-008 (P0):** National encryption keys MUST be separable by
country, with key rotation and revocation.

**FR-FED-009 (P1):** The platform MUST support dedicated national
deployment or logically isolated national tenant deployment according to
each country's sovereignty requirement.

**FR-FED-010 (P0):** Platform support staff MUST have no default
permission to read national case content.

## 6.12 Traveller movement and immigration compliance

**FR-MOV-001 (P1):** The system MUST distinguish expected itinerary
data, airline operational events, and actual border entry/exit events.

**FR-MOV-002 (P1):** API data and PNR data MUST be modelled separately.

**FR-MOV-003 (P1):** A booking or PNR record MUST NOT be treated as
proof that travel occurred.

**FR-MOV-004 (P1):** Airline departure/arrival/no-show/cancellation
events MUST NOT be treated as proof of border crossing.

**FR-MOV-005 (P1):** Actual movement events MUST be sourced from an
authorised national border-control system or other explicitly accepted
authoritative source.

**FR-MOV-006 (P1):** Each movement event MUST store source, event type,
event time, source time zone, ingestion time, checkpoint, country,
document reference, identity verification reference, and
correction/reversal state.

**FR-MOV-007 (P1):** The ingestion pipeline MUST be idempotent and
tolerate duplicate, delayed, corrected, reversed, and out-of-order
events.

**Withdrawn in v3.6 (ADR-064):** FR-MOV-008 to FR-MOV-015 below are no
longer requirements. Overstay, stay counting, extensions and compliance
attestations are the immigration system's business; VNTI keeps only the
border entry event intake (FR-MOV-005 to FR-MOV-007), which confirms
partially verified travellers on first entry (ADR-061).

**FR-MOV-008 (P1):** The reconciliation engine MUST compare expected
movement with actual movement and create discrepancies for review; a
discrepancy alone is not a violation.

**FR-MOV-009 (P1):** The compliance engine MUST calculate stay duration
according to destination-specific rules, including multiple entries,
extensions, grace periods, visa types, and local legal counting rules.

**FR-MOV-010 (P1):** Missing exit data MUST NOT automatically create an
overstay finding.

**FR-MOV-011 (P1):** Only a violation established by an authorised
source or reviewed under destination rules may be labelled as an
established violation.

**FR-MOV-012 (P1):** The system MUST support corrections and disputes to
movement history.

**FR-MOV-013 (P1):** The system MUST support a Travel Compliance
Attestation that states jurisdictions covered, coverage period, source
completeness, verification timestamp, and known limitations.

**FR-MOV-014 (P1):** The attestation MUST NOT claim global compliance
when only a subset of participating countries supplies data.

**FR-MOV-015 (P1):** A destination MUST receive a summary or signed
attestation rather than raw movement history unless its legal agreement
explicitly permits more detailed data.

## 6.13 API/PNR and integration hub

**FR-INT-001 (P0):** All external integrations MUST use adapter
interfaces and must not leak vendor-specific models into the domain
layer.

**FR-INT-002 (P1):** The integration hub MUST support API/PNR, KYC,
biometric, document verification, financial verification, security
screening, payment, notification, and national border-system adapters.

**FR-INT-003 (P1):** Each adapter MUST declare supported operations,
data categories, country availability, authentication method, timeout,
retry policy, and data-retention constraints.
(v1.2) The declaration MUST also include processing and storage
locations (FR-KYC-007).

**FR-INT-004 (P1):** External calls MUST use correlation IDs and
structured audit events.

**FR-INT-005 (P1):** Webhooks MUST be authenticated, replay-protected,
idempotent, and schema-versioned.

**FR-INT-006 (P1):** The system MUST support sandbox/mock adapters for
every integration category.

**FR-INT-007 (P1):** Failed integrations MUST be visible in operational
dashboards and workflow state.

## 6.14 Audit, privacy and governance

**FR-AUD-001 (P0):** The system MUST record security-relevant actions
and all application, evidence, policy, payment, decision, credential,
and data-sharing state changes.

**FR-AUD-002 (P0):** Audit records MUST be append-only and
tamper-evident.

**FR-AUD-003 (P0):** Audit records MUST identify actor, role, country,
action, target, timestamp, reason, correlation ID, and outcome.

**FR-AUD-004 (P0) (amended v3.33):** The system MUST support configurable retention
policies by data category and jurisdiction. Cases and travel records are always
kept unless a deployment sets a period; a setting per country in the portal is
built when a country asks for it (ADR-089).

**FR-AUD-005 (P0):** The system MUST support consent records with
purpose, version, timestamp, method, scope, and withdrawal status.

**FR-AUD-006 (P0):** Consent MUST NOT be treated as a substitute for
legal authority where the law requires another basis.

**FR-AUD-007 (P0):** The system MUST support data access, correction,
export, and deletion/retention restriction requests subject to
applicable legal obligations.

**FR-AUD-008 (P0):** Sensitive data MUST be encrypted in transit and at
rest.

**FR-AUD-009 (P0):** The system MUST use least privilege and separation
of duties.

**FR-AUD-010 (P0):** The system MUST support dual control for critical
operations such as identity merge, key rotation, policy publication, and
exceptional data disclosure.

**FR-AUD-011 (P1) (v1.2):** The traveller MUST be able to see a
disclosure log of what data and evidence was disclosed to which
destination, verifier or carrier, when and for what purpose, except
where a destination's law requires an entry to be withheld; withheld
entries MUST be recorded with their legal basis.

## 6.15 Notifications and applicant experience

**FR-NOT-001 (P0):** The system MUST notify applicants of submission,
payment status, additional-information requests, status changes,
decisions, and credential issuance.

**FR-NOT-002 (P0):** Notifications MUST be configurable by country,
language, channel, and template version. (v2.4) Any ISO 639 language
MAY be used; the traveller receives the template in their language,
else in the same primary language, else in English.

**FR-NOT-003 (P0):** Sensitive decision or intelligence details MUST NOT
be sent through insecure notification channels.

**FR-NOT-004 (P0):** The traveller portal MUST show per-destination
application status and next required action.

**FR-NOT-005 (P0):** The portal MUST distinguish "submitted", "under
assessment", "approved", "rejected", and "authorisation active".

**FR-NOT-006 (P1):** The platform SHOULD support Arabic and English
initially, with localisation infrastructure for further languages.

## 6.16 Administration, dashboards and reporting

**FR-ADM-001 (P0):** Country administrators MUST manage country users,
roles, application products, fee schedules, workflows, policies,
integrations, and notification templates.

**FR-ADM-002 (P0):** Platform administrators MUST manage platform-wide
configuration without unrestricted access to national case content.

**FR-ADM-003 (P0):** Dashboards MUST show application volumes,
processing time, queue age, pending external checks, payment failures,
decisions, credential status, and integration health.

**FR-ADM-004 (P0):** Reports MUST be country-scoped and
permission-controlled.

**FR-ADM-005 (P1):** The platform SHOULD support aggregated, anonymised
programme metrics for the VNTI operator, subject to country agreements.

**FR-ADM-006 (P1) (v2.1):** Each deployment MUST keep editable staff
roles whose permissions come from a catalogue defined in code, grouped
by module. The administrator role MUST always keep user and role
management. Effective permissions MUST be issued at sign-in (ADR-039).

**FR-ADM-007 (P1) (v2.1):** An administrator MUST be able to grant or
deny one permission to one account for a period, with a reason. A deny
MUST win over every grant. Nobody MAY change their own permissions.

**FR-ADM-008 (P1) (v2.1, amended v2.5):** A node MUST support
integration clients, each for another member country or for an outside
system: a secret shown once and stored hashed, a TOTP key shown once and
stored encrypted, scopes limited to the permissions assignable to that
kind of client, and an allowlist of IP addresses or networks. A token
MUST need the secret and a TOTP code that was not used before. Calls
from other addresses MUST be refused and audited. Creation, every change
of scopes or networks, and reinstatement MUST need an administrator
other than the one who made the change (ADR-039, ADR-047).

**FR-ADM-009 (P1) (v2.1):** A country MUST be able to keep versioned
settings (branding, case-handling defaults, evidence thresholds) with
one active version activated by a second person. Retention, programme
switches, legal bases and connections MUST stay in deployment
configuration. Secrets MUST NOT be part of settings.

**FR-ADM-010 (P1) (v2.5):** A country MUST accept a message from another
member country only under a grant it gave that country: valid client
credentials with TOTP, an active grant, a listed address and the
permission for that message type, in addition to the message signature.
A grant MUST NOT give access to case data of the granting country. A
suspension or a narrower grant MUST take effect without waiting for a
token to expire. Every refusal MUST be audited with the address and the
reason (ADR-047).

**FR-ADM-011 (P1) (v2.9):** Each country MUST offer its staff one
government portal. Case work (the National Node) and citizen profile
work (the home service: duplicates, identity continuity, data requests,
trust store, integrations, audit) MUST be sections of
that portal, shown by the permissions of the signed-in staff. Each
country MUST have one staff account per person, held at the node. The
home service MUST accept a staff token only from its own country's node,
only for a staff role, and MUST grant only the home permissions that the
token's citizen profile permissions map to, so case permissions never
open citizen profiles and the two stores' data stays separate. There is
no separate operations console. Technical commands (migrations, seed
data, development secrets, trust tooling) stay in `Vnti.Admin` without
a user interface (ADR-052).

**FR-ADM-012 (P1) (v3.1):** Access at a node MUST be the role plus
attribute rules. A staff account MAY hold extra roles, a list of
networks, an access period and the highest risk level of case it may
grant. The period and networks MUST be checked at sign-in and on every
request; the period also at refresh; the risk ceiling on every grant,
with refusal and referral left open. An integration client for an outside
system MAY hold roles, of which it gets only the permissions an outside
system may hold, and every client MAY have an access period checked at
token issue and on every call. Nobody changes their own rules; every
change MUST be audited with its reason, and a change to a client's roles
or period MUST be approved by a second administrator (ADR-055).

**FR-ADM-013 (P2) (v3.2):** In both portals every required field MUST
show a red star; validation messages MUST appear under the field in the
page's language, not as browser messages; notices MUST appear at the top
right (top left in right-to-left languages); after a successful add or
edit on a detail page the portal MUST return to the list page and show
the notice there (ADR-059).

**FR-ADM-014 (P2) (v3.3):** Each country MUST be able to give a staff
account the Technical administrator role, which holds every permission a
staff account of that country can hold (case work, services, workflows,
users, roles, settings, integrations, reports and citizen profile work)
and no permission of another kind of account or of another country. Dual
control and attribute rules MUST still apply to it (ADR-060).

## 6.17 Trusted-traveller programme features (v1.4)

**Withdrawn in v3.6 (ADR-065):** FR-PRG-001 to FR-PRG-003 below are no
longer requirements: the home-country attestation is removed and a
destination uses the home or primary country's first approval (FR-OPS-012).

**FR-PRG-001 (P1) (v1.4):** A participating country MAY offer
home-country attestations to holders of its own passports. The traveller
requests one through their home service with consent (v1.6: the home
service and the node are the same country's); only the fields needed for the
request (name, date of birth, nationality, passport details, chip status
and identity check summary) reach the home node. A home-country
supervisor issues, refuses or revokes it; automation never decides.

**FR-PRG-002 (P1) (v1.4):** A home-country attestation MUST be signed by
the home node's federation key, bound to the passport by a digest over
an attestation identifier, issuing country, document number and date of
birth, and MUST expire at most five years after issue and never after
the passport. It states citizenship and that no criminal conviction is
on record in the home country; it is evidence, never an approval.

**FR-PRG-003 (P1) (v1.4):** Each destination product MUST declare
whether it ignores (`none`, default), accepts or requires a home-country
attestation. When accepted or required, the traveller's home service sends a valid
attestation with the application; when required and missing, neither the
home service nor the node accepts the application. The destination workflow
re-verifies the signature and passport binding in the `homeAttestation`
activity; any result other than passed goes to an officer.

**FR-PRG-004 (P1) (v1.4):** The traveller MUST be able to see every valid
authorisation in one combined card view (portal, printable, and the
mobile app) showing name, masked passport number, each destination with
its validity and fast-track entitlement, and any home-country
attestation. The view is not a travel document and is not signed by
VNTI; border checks use each destination's own credential.

**FR-PRG-005 (P1) (v1.4):** The application screen MUST offer selection
of all destinations that take applications in one action and a
per-destination priority flag. Priority is carried to the destination
and orders its queue after the decision target. No application is sent
to a destination the traveller did not select.

**FR-PRG-006 (P1) (v1.4):** Each country MUST publish a country profile:
participation tier `full` (takes applications) or `lanesOnly` (provides
fast-track lanes, takes no applications), whether it offers home-country
attestations, its nationality code, and a public description of its
fast-track lanes; the profile goes to every home service in the member
directory (v1.6). The home service and the node MUST refuse applications
to a lanes-only country.

**FR-PRG-007 (P1) (v1.4):** A product MAY grant fast-track lane
entitlement. The entitlement MUST be recorded on the authorisation and
carried in the credential, the verification answer and the border
write-back. It never replaces the border admission decision.

**FR-PRG-008 (P1) (v1.4):** The traveller MAY record an employer
(organisation, role, country, registration number), stored encrypted.
A product MAY ask for it and MAY require it. When the traveller changes
it, each destination that received it for an open or active
application MUST be told and MUST keep the new value; where an
authorisation is active, an officer review task MUST open. No status
changes automatically.

**FR-PRG-009 (P1) (v1.4):** The traveller's home service MUST remind the traveller once
before an authorisation expires (default 90 days, configurable) and
MUST offer one-step renewal: a new application to the same destination
and product with the earlier answers and the current profile, linked to
the authorisation it renews. The destination decides the renewal as a
new application.

**FR-PRG-010 (P1) (v1.4):** A traveller who lost or replaced a phone
MUST be able to cancel every wallet copy of their authorisations. Each
destination retires the credential's status list entry permanently,
assigns a new one and sends a fresh wallet offer; the authorisation
itself stays valid.

**FR-PRG-011 (P1) (v1.4):** The mobile app MUST block screenshots and
screen recording, and the card screen MUST show a moving watermark and
the time its data was last refreshed.

**FR-PRG-012 (P1) (v2.0):** The workflow MUST offer an activity
`cardIssuance`. When the application holds an active authorisation it
MUST ask the traveller's home service for the card
(`Traveller.CardIssuanceRequested.v1`); otherwise it MUST record
"skipped". It MUST NOT wait or change a decision, and a human task
followed by another step MUST continue the run.

**FR-PRG-013 (P1) (v2.0):** The home service MUST issue one card per
traveller and travel document, numbered `VNTI-<home>-<8 characters>`,
valid up to five years and never past the document's expiry. A new
travel document MUST cancel the card. The wallet card (the combined
card view) MUST show the card number, version, validity and every
currently valid authorisation.

**FR-PRG-014 (P1) (v2.0):** Where the home country prints cards
(`Programme:PhysicalCard:Enabled`), the first card issuance MUST create
a print order at the country's print bureau through the port
`ICardPrintProvider`, sending no photo, biometrics, answers or
financial data. The home service MUST follow the order to printed,
dispatched, delivered or failed, and retry orders the bureau could not
take.

**FR-PRG-015 (P1) (v2.0):** A traveller MUST be able to ask for a
reprint, which makes the next card version of the same number; only
one order may be open at a time. Later grants MUST NOT reprint the card
automatically.

## 6.18 Changes agreed in the page walkthrough (v3.5)

Decided by Ahmad on 18 December 2026 (ADR-063). Behaviour for testers:
docs/requirements/VNTI-BRD-001-agreed-behaviour.md.

**FR-WLK-001 (P0):** The registration page MUST ask the nationality before
the account is created and MUST send a citizen of another member country
to that country's portal.

**FR-WLK-002 (P0):** Each country MUST be able to set a minimum age
(default 18), a minimum remaining passport validity in months (default 6)
and whether it accepts only a passport whose chip VNTI verified (default
no). The home service MUST check them before payment and name the country
whose rule is not met.

**FR-WLK-003 (P0):** A member's citizen MUST NOT be offered, or be able
to send, an application to their own country.

**FR-WLK-004 (P0):** Documents MUST be collected only in the profile: the
union of the types any member asks for, each required only for the
countries the traveller chose. Apply, add-country and renew MUST NOT ask
for documents.

**FR-WLK-005 (P1):** A first application MUST go through one guided flow
(details and passport, countries, what they ask for, identity check,
review and submit). Until it is submitted the traveller portal MUST show
only the flow, sign out, language, help, member-country information and
the data-subject rights pages.

**FR-WLK-006 (P0):** Travellers and staff MUST be able to reset a
forgotten password with a single-use code sent by e-mail; the answer MUST
NOT reveal whether the address has an account, and a reset MUST revoke
the account's refresh tokens.

**FR-WLK-007 (P0):** The home service MUST compare the typed name, date
of birth and nationality with the chip's DG1 (or, without a chip, the
printed MRZ) and record a mismatch as failed evidence that sends the
profile back for correction.

**FR-WLK-008 (P1):** The home service MUST act as the terminal for Active
Authentication and Chip Authentication, with the phone relaying the
commands, and MUST treat a failed answer as a failed chip. The check
counts only when DG14 and DG15 passed Passive Authentication. The officer
MUST see whether the check passed, failed or was not run.

**FR-WLK-009 (P1):** The app MUST read the printed MRZ on the device from
the camera or a gallery picture without uploading the picture (v3.25: except
for a passport without a chip, FR-APP-074); the home
service MUST check the check digits again and record the comparison as
low-assurance evidence, shown to the officer as printed MRZ only.

**FR-WLK-010 (P1):** At intake each destination MUST match the applicant
against its own earlier applications and decisions only (document number
and keyed identity), show them to the officer and offer them to workflow
conditions and risk criteria.

**FR-WLK-011 (P0):** Watchlist screening MUST cover every name the
destination received, and each hit MUST say which name matched.

**FR-WLK-012 (P1):** Officers MUST choose a decision reason from the
country's list; an internal note MUST stay at the destination; a note to
the traveller MAY be written only where the country allows free text, and
the hosting country MUST NOT be able to read it.

**FR-WLK-013 (P0):** The pre-clearance MUST NOT ask trip questions
(purpose, dates, length of stay, funds). They belong to Get clearance.

**FR-WLK-014 (P1):** Get clearance MUST open only within the destination's
window before departure, re-check the traveller's identity, ask the
country's trip form (purpose from the country's list) and run the
destination's trip workflow; automatic clearance MUST be a workflow switch.
No answer before departure MUST mean normal border processing, and a
refused trip MUST NOT revoke the pre-clearance by itself.

**FR-WLK-015 (P0):** A document MUST go to a destination only if the
destination asks for its type, the hosting country has not withheld that
type for that destination and the traveller consented.

**FR-WLK-016 (P1):** A hosting country MUST be able to withhold a document
type from a named destination (dual control). A withheld type MUST NOT
block submission; the traveller MUST be told before payment and the
officer MUST see it as withheld by the hosting country.

**FR-WLK-017 (P1):** In production the government portal MUST be reachable
only from the country's internal network.

Acceptance tests (v3.5):

- **AT-067:** a citizen of another member country is sent to their own portal at registration (FR-WLK-001).
- **AT-068:** a traveller under a country's minimum age, or with too little passport validity, is told before payment (FR-WLK-002).
- **AT-069:** a forgotten password is reset with the e-mailed code; a wrong code five times voids it (FR-WLK-006).
- **AT-070:** a DG1 or printed MRZ that does not match the typed details fails the data match (FR-WLK-007, FR-WLK-009).
- **AT-071:** a chip with copied DG14/DG15 but other private keys fails the clone check (FR-WLK-008).
- **AT-072:** a hit on a native-script name records that name (FR-WLK-011).
- **AT-073:** an unknown decision reason is refused; the traveller sees the reason label and the note, not the internal note (FR-WLK-012).
- **AT-074:** a destination that takes financial evidence receives the statement file; one the hosting country withholds it from sees it as withheld (FR-WLK-015, FR-WLK-016).

## 6.19 Changes agreed in the officer portal walkthrough (v3.6)

Decided by Ahmad on 18 and 19 December 2026 (ADR-064 to ADR-068).
Behaviour for testers: docs/requirements/VNTI-BRD-002-government-portal.md.

**FR-OPS-001 (P0):** Every list page MUST filter by a From/To range of the
country's local days (default the last 30, at most one year, From not
after To, neither after today), and the API MUST refuse an invalid range.

**FR-OPS-002 (P0):** The Applications queue MUST search by application
number, passport number and name, exactly, through keyed lookups, and
MUST audit every search.

**FR-OPS-003 (P1):** The queue MUST offer My cases, Unclaimed and All, and
Claim next MUST give two officers pressing at once two different cases.

**FR-OPS-004 (P0):** A decision, an information request and a screening
hit resolution MUST need the officer's claim (a supervisor may resolve a
hit without it).

**FR-OPS-005 (P1):** A supervisor MUST be able to release or reassign a
claim with a reason; a claim idle longer than the country's setting MUST be
released automatically.

**FR-OPS-006 (P1):** Staff MUST be shown by display name, never by account
id, and the portal MUST check permissions, never role names.

**FR-OPS-007 (P1):** Each country MUST be able to select a screening
workflow that runs in front of every service workflow from receipt.

**FR-OPS-008 (P1):** Trip clearances MUST replace movement compliance in
the portal: a destination sees only trips to itself; the hosting country
sees its profile holders' trips with status only, under its own
permission, every view audited.

(v3.35: who may suspend, reinstate and revoke, and what needs a supervisor, is FR-OPS-069.)

**FR-OPS-009 (P1):** Suspended MUST be a separate traveller status. Status
changes MUST take a reason from the country's list; a suspension MAY end on
a chosen day and MUST then be reinstated automatically.

**FR-OPS-010 (P0):** A revocation by staff MUST take effect only after a
second supervisor approves it.

**FR-OPS-011 (P1):** Workflow facts MUST include the applicant's age, the
passport expiry and the months of passport validity left.

**FR-OPS-012 (P1):** A destination service MUST state whether it ignores,
accepts or requires the first approval of the traveller's home or primary
country; required MUST be checked at apply and at intake.

**FR-OPS-013 (P0):** A request to another member country MUST go directly
to that country's node, signed by the requester, and the answer MUST be
signed by the provider and bound to the request.

**FR-OPS-014 (P1):** The provider MUST match the person by passport
number, issuing country and date of birth only, and each country MUST set
a response target shown to both sides.

**FR-OPS-015 (P1):** Connections that HTTP steps call MUST be managed in
the portal under dual control; the secret MUST be write-only and stored
encrypted; the deployment's allowed hosts remain the outer bound.

**FR-OPS-016 (P1):** Countries MUST be able to add HTTP, Notification,
Document and Additional information activities to a versioned catalogue
published by a second supervisor; a Document or Additional information
step MUST ask the traveller and wait, and no answer MUST never refuse.

**FR-OPS-017 (P2):** A workflow MAY hold a one-off block; a new workflow
MAY start blank; an export MUST carry the activities, blocks and forms it
uses.

**FR-OPS-018 (P1):** A new service MUST be created through a guided form,
not by editing its definition as JSON; an automated grant MUST name the
step a case goes to when not every finding is satisfied.

Acceptance tests (v3.6):

- **AT-075:** a list request with From after To, or To after today, returns 400 (FR-OPS-001).
- **AT-076:** two officers pressing Claim next at once get different cases; deciding an unclaimed case returns 409 (FR-OPS-003, FR-OPS-004).
- **AT-077:** a supervisor release frees the claim and writes an audit entry; an idle claim is released by the job (FR-OPS-005).
- **AT-078:** the country's screening workflow runs before the service's first step (FR-OPS-007).
- **AT-079:** a destination lists only its own trip clearances; the hosting country's view needs `profiles.trips` (FR-OPS-008).
- **AT-080 (amended v3.35):** a revocation an officer asks for changes nothing until a supervisor approves; a supervisor's own applies at once unless the country asks for two (FR-OPS-069); a suspension with an end day is reinstated by the job (FR-OPS-009, FR-OPS-010).
- **AT-081:** a request matching nobody is answered "no record" at once; a match is released by an officer with a signed answer (FR-OPS-013, FR-OPS-014).
- **AT-082:** a connection proposed by one administrator is used by an HTTP step only after another approves it (FR-OPS-015).
- **AT-083:** a published Document activity in a service asks the traveller; the run continues after the answer (FR-OPS-016).
- **AT-084:** an exported workflow imported on another node brings its activity and form (FR-OPS-017).

## 6.20 Officer portal open items closed (v3.7)

Source: Ahmad, 19 December 2026 12:11 UTC, open items O37 to O40 of v3.6.

**FR-OPS-019 (P1):** When an information request asks for documents or a
form, the traveller MUST be able to attach one file per requested document
and fill the form inside the answer, on the web portal and in the mobile
app. The node MUST check the answer again: every required document has a
file (PDF, JPEG or PNG, at most 5 MB each and 10 MB together, signature and
malware checked), every required form field is answered with a valid value,
and text is required only when neither documents nor a form are asked. The
form MUST be the one the officer asked for, frozen when asked. The officer
MUST see the files among the case attachments under the requested document's
name and the form answers with their labels.

**FR-OPS-020 (P1):** The provider of a country request MUST be able to ask
the requester for clarification; the request then waits for the requester,
the requester's answer restarts the response target, and every question and
answer MUST be kept with the request and audited on both sides.

**FR-OPS-021 (P1):** The requester MUST be able to withdraw a country
request with a reason while it is unanswered (pending or waiting for
clarification); a withdrawn request MUST NOT be answered.

**FR-OPS-022 (P2):** Tables of withdrawn functions (home-country
attestation, stay-compliance discrepancies and stay extensions) MUST be
removed by migration once no deployment holds real data in them.

Acceptance tests (v3.7):

- **AT-085:** an answer without a required document, or with a file that is not PDF, JPEG or PNG, returns 400; a valid answer stores the file, and the officer sees it under the document's name (FR-OPS-019).
- **AT-086:** a provider's clarification question reaches the requester; the requester's answer sets the request back to pending with a new response target (FR-OPS-020).
- **AT-087:** a withdrawal reaches the provider, which can no longer answer; withdrawing an answered request returns 409 (FR-OPS-021).
- **AT-088:** after migration the node has no movement_discrepancy or home_attestation_case table and the vault no home_attestation_record (FR-OPS-022).

## 6.21 Several risk matrices per country (v3.8)

Source: Ahmad, 19 December 2026 18:48 and 18:49 UTC; ADR-069.

**FR-OPS-023 (P1):** Each country MUST be able to keep several named risk
matrices (code, name per language, description, size, criteria, painted
cells, bands). A matrix MUST be versioned; a version MUST be published by a
supervisor other than the one who submitted it, and a published version
MUST NOT change.

**FR-OPS-024 (P1):** A risk assessment step MAY name a matrix of the
library. When the service version is submitted, the latest published
version (or the version the step names) MUST be pinned in the step and the
matrix copied in; submission MUST fail when the matrix is not published. A
step that names no matrix MUST run the country default kept in country
settings, which also runs when an application is received.

**FR-OPS-025 (P1):** The matrix a case runs MUST be chosen with ordinary
workflow routing (branch on nationality, vetting basis or any other fact,
or a nationality workflow); no separate routing mechanism.

**FR-OPS-026 (P1):** Each assessment MUST record which matrix and version
produced the level; the officer MUST see it next to the level, and the
fact `risk.matrix` MUST name it for later conditions. The level stays the
country's own and never refuses on its own (ADR-049).

Acceptance tests (v3.8):

- **AT-089:** the submitter of a matrix version cannot publish it (403); a second supervisor can (FR-OPS-023).
- **AT-090:** validating a service whose risk step names an unpublished matrix reports it (FR-OPS-024).
- **AT-091:** a Jamaican citizen's application to Trinidad and Tobago runs the Jamaican citizens workflow, whose risk step names the CARICOM matrix; the case shows "CARICOM v1" (FR-OPS-025, FR-OPS-026).

## 6.22 Reusable blocks in the seeded workflows, draft deletion (v3.9)

**FR-OPS-027 (P1):** Seed files MUST carry the steps that several seeded
workflows share as reusable blocks (passport and watchlist checks, risk by
nationality, re-check before a trip), seeded and published before the
products, and the seeded workflows MUST place those blocks instead of
repeating the steps.

**FR-OPS-028 (P2):** A country activity MUST NOT require an icon or a
colour; neither is shown.

**FR-OPS-029 (P1):** A person with `products.manage` MUST be able to delete
a draft version of a workflow, block, catalogue activity or risk matrix.
Submitted and published versions MUST NOT be deletable. Each deletion MUST
be audited.

**FR-OPS-030 (P2):** On the risk matrices page each matrix card MUST open
the matrix.

**FR-OPS-031 (P2):** The government portal MUST NOT keep a separate Products
page: new services are created from Workflows, the policy simulation runs from
the workflow editor, and the legal-basis register is shown on Country settings,
with a banner on Workflows while it blocks publication.

Acceptance tests:

- **AT-092:** a seeded node lists the published blocks passport-checks, risk-by-nationality and trip-recheck, and its seeded destination service places them (FR-OPS-027).
- **AT-093:** a draft workflow version is deleted (204) and disappears; deleting a published version is refused (409) (FR-OPS-029).
- **AT-094:** a catalogue activity is created without icon or colour and validates (FR-OPS-028).

## 6.23 Workflow activities (v3.10)

This section explains the workflow activities, so that product owners,
testers and country administrators read one description. Its first version
described the build on trunk (PR 1 to 46). Ahmad then changed four
activities (21 December 2026 07:12 UTC, ADR-071), and this section
describes the result. FR-OPS-032 and FR-OPS-033 record rules that were
already built; FR-OPS-034 to FR-OPS-039 are the ADR-071 changes.

### 6.23.1 What an activity is

A workflow is a list of steps. A step of type **Activity** does one piece
of business work for the case (screen the person, check the passport, take
payment) and records its result. The result becomes the fact
`activity.<code>`. A later **Condition** step can branch on that fact, for
example "if `activity.screening` is `possibleMatch` or `match`, go to
officer review".

An activity never decides the case. The decision steps do that: Policy
evaluation, Officer review and Automatic grant, which never refuses. The
other step types are not activities:

- Timer and Wait for event: wait steps.
- Parallel, Block and End: flow steps.
- HTTP request and Notify traveller: integration steps.

### 6.23.2 Two kinds of activity

**Built-in (operational) activities.** Their behaviour is code. Every
country has the same set. A country places them in its workflows and
cannot edit them. They appear on the Activities page marked "built in".

| Code | What it does | Results | Waits | Trip path |
|---|---|---|---|---|
| `screening` | Screens the applicant against this country's watchlists | clear, possibleMatch, match, unavailable | no | allowed |
| `sltd` | Checks the passport against lost and stolen documents through the national bureau | clear, possibleMatch, match, unavailable | no | allowed |
| `chipVerification` | Re-runs Passive Authentication on the disclosed chip data | passed, review, failed | no | allowed |
| `identityEvidence` | Passes when every reported identity and biometric check passed | passed, review | no | allowed |
| `financialEvidence` | Passes when the financial assertions are present and carry no validation issue | passed, review | no | allowed |
| `payment` | Makes the fee due; the run waits for the provider's confirmation | passed | yes | not allowed |
| `destinationIdentity` | The traveller completes this country's identity session (chip, selfie, liveness) | passed, review, failed, unavailable | yes | not allowed |
| `riskAssessment` | Runs the risk matrix the step names (or the country default) with what the run knows now; sets risk level, likelihood, severity and matrix | passed | no | allowed |
| `requestInformation` | Asks the traveller for documents or information and waits for the answer or the reply period | passed (answered), failed (no answer in time) | yes | allowed |
| `consultIssuer` | Before a trip, asks the traveller's home country whether profile, passport, identity evidence and card still stand | passed, review, failed, unavailable | yes | trip only |
| `cardIssuance` | After a grant, the home service puts the authorisation on the traveller's card | requested, skipped, unavailable | no | not allowed |

"Trip path" is the part of the workflow that runs when the traveller asks
for clearance before a trip (section 6.18). A pre-travel check may not
grant, refuse, open an officer task, take payment, issue a card or start an
identity session. Validation rejects those steps there.

**Country (catalogue) activities.** A country adds its own activities on
Workflow > Activities. There are three categories:

| Category | Configuration | Becomes at run time | Result fact |
|---|---|---|---|
| HTTP | A named connection (FR-OPS-015), method GET/POST/PUT, path, up to 20 body fields, up to 10 outputs (JSON pointers), success codes | An HTTP request step | `http.<stepId>.result` (passed, failed, unavailable), `http.<stepId>.status` and one fact per output |
| Notification | A message of up to 500 characters using only the notification placeholders; recipients: traveller, officers or both; for officers, a role | A Notify step | none |
| Additional information | An introduction, a form of Workflow > Forms (required), a reply period of 1 to 30 days | A `requestInformation` step | `info.<stepId>.result` and `activity.requestInformation` |

A country can no longer add a **Document** activity (ADR-071). The
officer asks for documents from a claimed case (section 6.23.6). Document
versions published before ADR-071 still run where a service uses them.

**What an HTTP step may send.** An HTTP activity never holds an address
or a secret; it names a connection. It may always send case references
and workflow facts:

- application number, service code and version;
- activity, finding and HTTP results;
- nationality, vetting basis and similar facts.

It may also send personal data:

- given names, surname and date of birth;
- passport number, document type, issuing country and expiry date;
- the traveller's answers.

Personal data goes only to a connection that two administrators approved
for it, typically an internal system such as the national civil register
or the NCB's link to INTERPOL databases. It goes only in a POST or PUT
body. The run log names the personal fields sent, never their values.

**Who a notification reaches.** The traveller is told through their home
service. Officers are told in the government portal, through the bell in
the header and the My notifications page. The officer who has claimed the
case is told. If nobody has claimed it, every active officer account
holding the step's role is told.

### 6.23.3 Life cycle of a country activity

1. A person with `products.manage` creates a draft with a code (2 to 40
   upper-case letters, digits or underscores, for example `POLICE_CERT`),
   a name in English and Arabic, an optional description, the category and
   the configuration. The category cannot change after the first version.
2. They edit the draft, then press **Submit** on the draft row and give a
   change note. Until then the version stays a draft and nobody can publish
   it; each row says what happens next.
3. A second person with `products.manage` publishes it. The submitter
   cannot publish their own version (dual control). A submitted version can
   instead be returned with a reason.
4. A changed activity is a new draft version. Only one version can be
   unpublished at a time. A draft can be deleted; submitted and published
   versions cannot.
5. Every change is audited.

### 6.23.4 How a workflow uses an activity

- The designer palette lists the built-in activities and the latest
  published version of each country activity. The designer does not offer
  a fixed older version. The definition format can hold one
  (`activityVersion`), for example in an imported workflow.
- Activities may also be placed inside a reusable block. A block may not
  hold Officer review or Automatic grant.
- When a workflow version is submitted, blocks are expanded first, then
  every country activity is replaced by a copy of its published
  configuration, then risk matrices are pinned. A later activity version
  therefore never changes an approved service; the country publishes a new
  workflow version to adopt it.
- If a step names an activity that has no published version, submission
  reports it and stops.
- "Applies to" is enforced at submission. A country activity on the trip
  path must apply to trips, and one on the application path must apply to
  applications.

### 6.23.5 Example (seeded Jamaica service)

The seeded Jamaica service runs, in order:

1. A Condition on `firstVisit`: a first-time visitor first does
   `destinationIdentity`.
2. The block `passport-checks`: `screening`, then `sltd`, then Policy
   evaluation.
3. The block `risk-by-nationality`: a Condition picks the matrix for
   `riskAssessment`. Non-member nationals (vetting basis visited, first
   visit or resident) get NON-MEMBER, CARICOM nationals get CARICOM, and
   everyone else gets STANDARD.
4. Officer review: the officer sees each activity result and the risk
   level, then decides.
5. `cardIssuance` runs after the decision.
6. On the trip path, the block `trip-recheck` runs: `consultIssuer`, then
   `screening`, then Policy evaluation.

No seed file holds a country catalogue activity; a country adds its own.

### 6.23.6 Documents and forms asked by the officer

On a claimed case whose workflow allows it, the officer's Request
information sends:

- a question;
- a reply period of 1 to 30 days;
- up to 10 named documents, each required or optional;
- optionally, a form of Workflow > Forms.

The traveller's app shows the documents to upload and the form to fill in.
An answer that lacks a required document is refused. The case returns to
the officer with the answer, the form answers and the files labelled with
the document names.

### 6.23.7 Rules

**FR-OPS-032 (P1):** A Document or Additional information activity with no
answer within its reply period MUST record `failed` and continue the
workflow; it MUST NOT refuse the case by itself (as built since v3.6).

**FR-OPS-033 (P1):** The activity steps that pay, start an identity
session, issue a card, open an officer task or grant MUST NOT be placed on
the trip path; validation MUST reject them (as built since v3.5).

**FR-OPS-034 (P1) (ADR-071):** An HTTP step MAY send personal data
(names, date of birth, passport details, answers) only to a connection
approved for personal data under dual control, and only in a POST or PUT
body. Submission MUST refuse any other case, and the runtime MUST NOT make
the call. The run log MUST name the personal fields sent and MUST NOT
contain their values.

**FR-OPS-035 (P1) (ADR-071):** A Notification step MUST name its
recipients: the traveller, officers or both. A notification to officers
MUST reach the officer who has claimed the case, or else every active
officer account holding the step's role. Officers MUST see their unread
messages in the government portal.

**FR-OPS-036 (P1) (ADR-071):** A country MUST NOT be able to add a
Document activity. The officer's request for information on a claimed
case MUST be able to name up to 10 documents, each required or optional,
and a form of the country's library.

**FR-OPS-037 (P1) (ADR-071):** An Additional information activity MUST
name a form of the country's library, and the form MUST exist when the
activity is submitted.

**FR-OPS-038 (P1) (ADR-071, O42):** "Applies to" MUST be enforced when a
service version is submitted, and the Activities page MUST NOT offer "Auto
process".

**FR-OPS-039 (P2) (ADR-071, O42):** Each information step MUST record its
own result as `info.<stepId>.result`, which conditions can test.

Acceptance tests (v3.10):

- **AT-095:** a service whose HTTP step sends the surname to a connection not approved for personal data is refused at submission; a connection proposed with "may receive personal data" shows it once a second administrator applies it (FR-OPS-034).
- **AT-096:** a notification step to officers on an unclaimed case leaves one unread message for each officer with the role; opening it marks it read; another account cannot mark it (FR-OPS-035).
- **AT-097:** creating a Document activity is refused; the officer asks for a bank letter on a claimed case; an answer without the file is refused and the file reaches the case labelled "Bank reference letter" (FR-OPS-036).
- **AT-098:** an Additional information activity without a form fails validation; with the TRAVEL-HISTORY form, the traveller sees the form, the run continues after the answer and `info.<stepId>.result` is passed (FR-OPS-037, FR-OPS-039).
- **AT-099:** an activity published for applications only, placed on the trip path, makes submission fail (FR-OPS-038).

**FR-OPS-040 (P2) (Ahmad 21 Dec 2026):** The New activity form for an HTTP
activity MUST offer a **Send** section (up to 20 rows: body field name and
the fact it takes its value from; case references, case facts, and personal
data in a separate group) and a **Read back** section (up to 10 rows: name
and RFC 6901 JSON pointer; each becomes `http.<stepId>.<name>`), plus
success codes. A GET sends no body, so the form hides Send for GET and
submission refuses an activity with fields on a GET. Field names and output
names are letters and digits, unique, and an output is never `status` or
`result`. Facts that depend on another step (`http.*`, `info.*`) are set in
the workflow designer, not in the catalogue.

**FR-OPS-041 (P2):** Submitting an HTTP activity that sends personal data
MUST fail when its connection exists and is not approved to receive personal
data; the message names the connection and the fields. A connection that
does not exist yet is checked again when the service version is submitted.

- **AT-100:** an HTTP activity sending `person.surname` to the built-in `national-register` connection (not approved for personal data) is refused at submission; one with fields on a GET is refused; one sending `application.number` and `applicant.nationality` with an output `/result/decision` is submitted, refused for its submitter's own approval, published by a second supervisor and keeps both lists (FR-OPS-040, FR-OPS-041).
- **AT-101:** on the Activities page a draft row shows a labelled Submit button and the next-step text; a submitted row shows Publish only to an account other than the submitter (FR-OPS-040).

`externalCheck` ("Check (legacy)") is an older form of `screening` and
`sltd`, kept so that old versions still run. New workflows should not use
it.

## 6.24 Lookup library (v3.12)

Ahmad, 21 December 2026: lookups work like the reference platform's System >
Lookups page (ADR-072). Before this, a list field's options came from lookups
defined inside each service version and no page showed them.

**FR-OPS-042 (P1):** The government portal MUST have a Workflow > Lookups page
for holders of `products.manage`: the country's lookups on the left (search,
active and total item counts) and the chosen lookup's items on the right
(order, code, labels, active from, active to, status), with "Used by" naming
the forms and service versions that name it.

**FR-OPS-043 (P1):** A lookup has a code (1 to 40 lower-case letters, digits or
'-', starting with a letter) that never changes, and a name per language
(English required). An item has a code (1 to 40 letters, digits, '-' or '_'),
unique in its lookup and never changed, a label per language (English
required), a sort order (lowest first, then code) and an active window. Items
MUST NOT be deleted: "Retire now" ends the window now, and clearing the end
date brings the item back. At most 200 lookups per country and 300 items per
lookup. Every change is audited.

**FR-OPS-044 (P1):** A form's list control and a service's choice question MUST
name a lookup of the library (a lookup a service still defines on its own is
also offered). When a service version is submitted, every lookup it names (its
own, its choice questions, its forms' list controls and the trip `purpose`
list) MUST be copied in from the library with its active items; a lookup the
library lacks keeps the service's own copy. Changing the library never changes
a submitted or published version.

**FR-OPS-045 (P2):** An officer's information request that carries a form MUST
offer the library's active items at the moment the request is sent.

**FR-OPS-046 (P2):** The page MUST export one lookup or all of them as a JSON
package (with retired items) and import such a package. Import checks the
whole package before writing; an existing lookup is skipped unless the user
ticks "Overwrite", which replaces its name and the items in the file and keeps
items the file lacks.

- **AT-102:** on a fresh TT stack the library holds `purpose` with 7 active items and names the seeded service; an item `sport` is added, a duplicate code is refused, `family` is retired and still listed as not active, changing its code is refused; export of `purpose` carries 8 items; an import without overwrite skips `purpose` and adds `region`; the next published service version offers `sport` and not `family` (FR-OPS-042 to FR-OPS-044, FR-OPS-046).
- **AT-103:** the form builder's "Options from lookup" lists the library lookups with their active items in the preview, and links to Workflow > Lookups (FR-OPS-044).

**FR-OPS-047 (P1) (v3.14):** Workflow > Pre-clearance MUST show the country's
pre-clearance service, not a list of services: its live version (traveller fee,
documents, entries, validity), every version with its status, a link to its
workflow, and one action to change it (open the pending draft, or create a new
version). While the country has no service the page MUST offer the guided
set-up form instead; there is no other "New service" action. Old `/services`
links MUST lead to the new page. Further services created by clone or import
are listed under "Other services in this country" so none is hidden.

- **AT-105 (v3.14):** on a fresh TT stack Workflow shows Pre-clearance and no Services entry; the page shows TT-PRECLEARANCE with its published version and fee; "Change (new version)" opens a draft in the editor, after which the page offers "Open draft"; `/services` redirects to `/preclearance`; Workflows has no New service button (FR-OPS-047).

## 6.25 Pay before review, operator collection and shared content (v3.15)

Source: ADR-073. Each destination charges its own fee before it reviews; a
country can let the platform operator collect for it; the operator edits the
shared traveller home page.

**FR-PAY-015 (P1):** A destination's case MUST wait in AwaitingPayment, with its
workflow not started, until the traveller has paid that destination's fee
(FeeDue `submission`). The home country's approval of its citizen's application
is the profile approval and charges only the home country's own fee. *Withdrawn in v3.19 by FR-APP-042: a destination charges nothing at
application; only the home approval waits for payment before its review.*

**FR-PAY-016 (P1):** "Single payment" (one payment for every chosen country,
ADR-049 decision 4) MUST NOT be offered: Country settings show per-country
payment only and saving another mode is refused; a submission always uses
per-country payment.

**FR-PAY-017 (P1):** Each node MUST have a collection mode, `country` (default:
its own merchant, ADR-032) or `operator`. In `operator` mode the node opens
and reconciles its checkouts through the operator payment service,
signing each call with its shared secret, and receives the provider's events
forwarded and signed by the operator; nothing else in the node changes.

**FR-PAY-018 (P1):** The operator payment service MUST keep, per payment, the
country, node order, application number, amounts, status and the node's fee
lines (recipient government or platform, account code, amount, tax), and no
traveller profile data. Chargebacks spread over the lines in proportion.

**FR-PAY-019 (P1):** For a country and currency the operator MUST prepare a
settlement statement of every paid payment not yet in a statement: government
lines net of chargebacks (owed to the country), platform lines (kept), tax
included, and a SHA-256 digest of the statement body. A payment counts in one
statement only. Recording the transfer needs the exact amount owed, a
reference and a date not in the future, and settles the statement once.

**FR-OPS-048 (P1):** The operator portal MUST offer sign-in and, by
permission, Overview (totals per country), Payments (filter by country,
status and period), Settlement (prepare, view, record a transfer), Countries
and Content. Roles: `operator-admin` (all), `operator-finance` (payments and
settlement), `operator-content` (content). Operator permissions MUST NOT be
assignable to any country's staff.

Overview, Payments and Settlement MUST be hidden from the menu, and their
pages MUST answer "not found", when the deployment's payment collection is not `operator`
(`VNTI_PAYMENT_COLLECTION`); amended in v3.16 at Ahmad's request, 22 December
2026.

**FR-OPS-049 (P1):** Content MUST edit the shared traveller home page: hero,
steps, questions and answers, notices (information or warning) and the
potential-countries data, text keyed by language with English required.
Publishing creates a new version and keeps the history; a draft can be
discarded.

**FR-OPS-050 (P1):** The published content MUST be served signed (JWS, ES256).
Each home service MUST verify it with the pinned public key before keeping it,
keep only a newer version, and serve its copy at `GET /shared-content` with the
sections its country hides removed and its own notice first. The traveller
portal's home page and potential-countries page MUST fall back to the built-in
text when there is none.

- **AT-106 (v3.15):** with `VNTI_PAYMENT_COLLECTION=operator`, a traveller applying to TT is sent to a checkout of merchant `operator`; the operator lists the payment as open with TT's fee lines; once paid at the simulator the operator records it as paid, forwards the event, and the TT case starts its review and is granted (FR-PAY-015, FR-PAY-017, FR-PAY-018).
- **AT-107 (v3.15):** the operator prepares a TT statement with a 64-character digest; recording a transfer with the wrong amount is refused; the right amount settles it and TT no longer has an open balance; a node call without the country's signature is refused (FR-PAY-019).
- **AT-108 (v3.15):** a content editor cannot read payments; a published version reaches the JM home service on its next sync and `GET /shared-content` returns it; before that it answers 204 and the traveller home page shows the built-in text (FR-OPS-048 to FR-OPS-050).
- **AT-109 (v3.15):** in country mode a JM citizen is approved at home first; TT then asks for its own payment before its review; a home refusal stops TT before it charges (FR-PAY-015, FR-PAY-016).

## 6.26 Pay once at home and entry rights at trip time (v3.16)

Source: ADR-074. The traveller pays one application fee to the home (or
residence) country; every member pre-clears by default; a nationality that
needs a visa for a destination buys an entry right at trip time, issued by that
destination's own eVisa system. FR-PAY-015 now applies only to a destination
service that still carries fee lines (one demo destination, TT, for testing).

**FR-PAY-020 (P1):** The home approval service MUST carry the application fee,
paid once before the home review with the home country's collection mode.
Destination pre-clearance services MUST be able to take no payment
(paymentRequired false); the seeded ones do, except TT (test fee TTD 200).
*Amended in v3.19 by FR-APP-042: destination services MUST take no payment.*
Adding a country later by amendment MUST NOT charge a new home fee. For a
citizen of a non-member country, the primary country that hosts the profile
charges its home approval fee on the visitor's free pre-clearance.

**FR-APP-030 (P1):** The consent screen MUST tick every member country that
accepts the traveller by default; the traveller MAY untick countries before
paying.

**FR-APP-031 (P1):** An application MUST show a main status (In progress,
Completed) and a sub status: Awaiting payment, Home review, Under review,
Action needed, Partially approved, Approved, Refused, Expired, Withdrawn. It is
In progress until every chosen country has decided. Completed with every
destination approved is Approved, with some approved Partially approved, with
none Refused (or Expired when every approval expired). While in progress,
Action needed comes first, then Awaiting payment, then Partially approved once
any country approved. A country added by amendment reopens it; a suspended or
revoked country no longer counts as approved. The card is released only when
the application completes and lists only approving countries.

**FR-PAY-021 (P1):** A destination service MAY define entry types (at most 10):
code, name in every content language, nationalities (alpha-3) that need it,
fee in the service currency owed to the government, entries (1 to 99 or
unlimited), stay days per entry (1 to 365) and valid days (1 to 3650, or until
the pre-clearance ends). A home approval service MUST NOT have entry types.
The government portal MUST edit them on the service version's Fees tab
(named Entry fees from v3.19).

**FR-PAY-022 (P1):** Get clearance MUST show, per granted destination, the
entry types offered to the traveller's nationality and the entry rights
already asked for. The traveller picks a type; the home service asks the
destination node; the node checks the active pre-clearance and the published
types, refuses a second open right of the same type, and answers with a
checkout of its own payment provider (or, for a fee of 0, goes straight to
issue). The fee is not refunded if the right is not issued.

**FR-PAY-023 (P1):** After payment the node MUST ask the country's eVisa system
(national authorisation port) to issue the right, retrying with backoff while
the system is unavailable, and keep the eVisa reference. The right's validity
MUST NOT go past the pre-clearance. Every border entry linked to the
pre-clearance uses one entry; at the limit the right is used up; past its
validity it expires. The node reports each state change to the home service.

**FR-PAY-024 (P1) (amended v3.32):** A trip MUST NOT go for clearance while the
nationality needs an entry right and holds no issued one that is valid with
entries left: it is refused (entry-right-required) without an entry type, and
with one it waits after its identity check (FR-APP-109, FR-APP-110). The trip path MUST see the facts
trip.entryRight.type, trip.entryRight.entriesLeft (999 unlimited) and
trip.entryRight.evisaReference.

- **AT-110 (v3.16):** the seeded JM service takes no payment and offers tourist-30 and business-multi to JOR and SYR only; TT keeps TTD 200; the JO home approval charges JOD 20; an entry type on a home approval is refused (FR-PAY-020, FR-PAY-021).
- **AT-111 (v3.16):** the status table of FR-APP-031 holds for every row, and an amendment reopens a completed application (FR-APP-031).
- **AT-112 (v3.16):** a JOR national granted by JM sees JM's entry types on Get clearance; Get clearance is refused with entry-right-required without a type; with tourist-30 the trip waits (v3.32), and after paying at the simulator the right is issued with an eVisa reference and the trip goes for clearance (FR-PAY-022 to FR-PAY-024).
- **AT-113 (v3.16):** one border entry uses the single entry of tourist-30 and the right is used up; a second request for an open type is refused (FR-PAY-023).
- **AT-114 (v3.16):** on the consent screen every accepting member is ticked; unticking one leaves it out of the submission (FR-APP-030).


------------------------------------------------------------------------

## 6.27 Traveller profile and application fixes from testing (v3.17)

Ahmad tested trunk after PR 57 on 22 December 2026 (11:42 UTC).

**FR-APP-032 (P0):** While the traveller chooses countries (the guided
application and the add-country page), no fee MUST be shown. The fees due
are shown on the review step before consent and on the application page.
Every member country the traveller may apply to MUST be ticked by default
in the guided application too (ADR-074, FR-APP-030).

**FR-APP-033 (P1):** The employer section MUST start with the employment
status: employed, self-employed, business owner or investor, not employed,
retired or student. Employed, self-employed and business owner or investor
MUST name the company and its country; only an employee MUST give a role.
The other statuses keep no company. The status is sent with the employer
details to a country whose service asks for them; a record saved before
has no status and is read as employed.

**FR-APP-034 (P1):** The profile page MUST have one Save for personal
details, a new passport, address and phone, and employment. Names in other
scripts, files and identity verification keep their own buttons, because
each adds, removes or runs one thing. A saved passport stays when the
passport fields are left empty. *Amended in v3.18 by FR-APP-041: names and
financial documents are saved with the same Save.*

**FR-APP-035 (P1):** The first step of the guided application MUST save
personal details and passport with one button and move on.

**FR-APP-036 (P0):** When identity verification does not make the profile
active, the traveller MUST be told which checks of that attempt failed;
for a failed document check, that the passport could not be confirmed
with the issuing country's records.

- **AT-115 (v3.17):** with every check passing, one Save on the profile
  stores personal details, address and employment; a business owner or
  investor with a company name and no role is accepted; a not employed
  traveller keeps only the status (FR-APP-033, FR-APP-034).
- **AT-116 (v3.17):** a Jordanian passport that is not on Jordan's
  simulated civil register fails identity verification with the document
  message; added to the register, it passes (FR-APP-036).

## 6.28 Destinations charge at trip time; provider steps on the provider's page (v3.18)

Ahmad tested trunk after PR 58 on 22 December 2026 (13:33 to 13:37 UTC).

**FR-APP-037 (P0):** At application the traveller MUST pay only the home
country's application fee. A destination's fee, when it has one, MUST be
charged at trip time as an entry right (FR-PAY-020 to FR-PAY-024). The
demo destination that charged before its review (TT) now sells a
synthetic trip-time entry right instead (visitor-90, TTD 200, one entry
within 90 days, JOR and SYR nationals). This amends ADR-074's test
destination; FR-PAY-015's waiting state stays in the code for a country
that still configures an application fee (O49). *Amended in v3.19 by
FR-APP-042: no destination can configure one.*

**FR-APP-038 (P0):** Every payment MUST go through the payment provider's
checkout page and return to the portal: after the application is
submitted, after countries are added, and after an entry right is
requested, the portal MUST send the browser straight to the checkout page
when a payment is due (SimPay on the simulator). A checkout that is not
open within 8 seconds leaves the traveller on the application or trips
page with its Pay button. An entry-right checkout MUST return to the
trips page; an application checkout returns to the applications page.

**FR-APP-039 (P1):** The traveller's identity check MUST run on the
identity provider's hosted page and return to the portal: the profile,
the guided application's identity step and the trip's identity re-check
send the traveller to the provider's capture page (SimID Verify on the
simulator) and receive a capture reference on return, which the home
service checks as before. A trip's capture is taken before the trip form
is filled, so nothing typed is lost. Without a configured provider page
(no `SIMULATOR_PUBLIC_URL`), the portal keeps the typed reference.

**FR-APP-040 (P1):** A destination's identity session (ADR-034) MUST open
in the same window and its result page MUST bring the traveller back to
the applications page.

**FR-APP-041 (P1):** Each page of the traveller's profile and application
flow MUST have one action row, at the bottom: on the profile, names in
other scripts and financial documents are edited in place and saved with
the one Save. Document uploads (sent as files when chosen) and the
identity check (the provider's page) are not saves and keep their own
controls.

**FR-APP-042 (P0, v3.19):** A destination service MUST NOT charge at
application. Publication MUST refuse a version of any service other than the
home approval that has fee lines, `paymentRequired` true or `feeDue`
`workflow`, with the reason "a destination service charges nothing at
application: remove its fees and sell entry types at trip time". The
government portal MUST NOT offer fee lines, a payment switch or an expedited
tier on a pre-clearance service; its Entry fees tab shows the currency and
the entry types sold at trip time. The traveller's review step MUST NOT show
a destination fee. The home approval keeps its application fee, exemptions
and the operator's platform fee.

- **AT-120 (v3.19):** a supervisor who adds a fee line, or switches payment
  on, in a pre-clearance service version is refused at publication with the
  reason above; a visitor whose primary country is JM pays JM's home
  approval fee only, and the settlement report shows that fee on JM's
  application account code (FR-APP-042).
- **AT-117 (v3.18):** a JOR traveller who submits an application to JO,
  TT and JM pays only the home fee; TT's case starts its review without a
  payment; on a trip to TT the traveller buys visitor-90 for TTD 200
  (FR-APP-037).
- **AT-118 (v3.18):** submitting the application sends the browser to the
  SimPay page; paying returns to the applications page; requesting an
  entry right sends it to SimPay and paying returns to the trips page
  (FR-APP-038).
- **AT-119 (v3.18):** Verify identity on the profile opens SimID Verify;
  choosing "Liveness fails (spoof)" returns to the profile with the
  failed checks; choosing "All checks pass" returns with the profile
  active (FR-APP-039).

## 6.29 Real identity check in the Android app (v3.20)

**FR-APP-043 (P0):** The Android app MUST check the traveller's identity
with a real provider's SDK. The app MUST NOT contain a simulated selfie
or a way to choose an outcome. When the home country has no provider
configured, the app MUST say so and record nothing.

**FR-APP-044 (P0):** The outcome MUST be read by the home country's
server from the provider, never taken from the phone. A capture MUST be
bound to the account that opened it, expire after 15 minutes and be used
once.

**FR-APP-045 (P0):** The live face MUST be compared with the portrait in
the passport chip (DG2), and only after the home service has verified the
chip. When the chip is not verified, liveness and face match are recorded
as not checked and the profile does not become active.

**FR-APP-046 (P0):** DG2 MUST go only to the traveller's own home country,
MUST NOT be stored or logged there, and MUST NOT be sent to a
destination. The provider's session (selfie) MUST be deleted once it is
judged.

**FR-APP-047 (P0):** Where a real provider is configured, a simulated
capture MUST be refused, except on local and demo stacks that switch it
on explicitly. A real capture MUST never be answered by a simulator.

**FR-APP-048 (P1):** A trip's identity re-check in the app MUST use a new
live capture and the chip portrait of the verified passport, accepted only
when the issuing country's signature covers it.

**FR-APP-049 (P1):** A provider fault (no licence, unreachable) MUST make
the check unavailable and an unfinished check inconclusive; neither MUST
be recorded as a failed identity. What was not tested (injection
detection) MUST be recorded as not checked.

- **AT-121 (v3.20):** with a verified chip and a live capture of the same
  person the profile becomes active; no DG2 is in the database
  (FR-APP-043 to FR-APP-046).
- **AT-122 (v3.20):** another person's face, a failed liveness, a capture
  opened by another account and a capture used twice do not activate the
  profile (FR-APP-044, FR-APP-045).
- **AT-123 (v3.20):** a changed chip portrait fails the chip check and the
  face is not compared (FR-APP-045).
- **AT-124 (v3.20):** a home country without a provider answers
  "not connected" to the app, and a provider without a licence is
  unavailable (FR-APP-043, FR-APP-049).

## 6.30 Home approval documents, adding countries and the case page (v3.21)

**FR-APP-050 (P0):** A home approval MAY ask for documents, each required or
optional. A required one MUST block the submission until it is uploaded, and
MUST go only to the home country's officers. Another country receives a file
only where its own service asks for that document (ADR-049 amendment).

**FR-APP-051 (P1):** "Add countries" MUST be hidden when every member country
is already in the traveller's open application. Otherwise it MUST list only
the countries not in it. An expired country is renewed, not added.

**FR-OPS-051 (P1) (amended v3.22, v3.33):** The officer's case page MUST have one
"Take action" button, which opens a dialog. The officer picks one
action (grant, refuse, request information and, where allowed, employer review,
return to a step or terminate) and one button in the dialog sends it. Claim,
release, reassign and "Take action" stand in one bar at the bottom of the page,
always in view. The page is
the same for a home approval and a destination case. Controls that act on one row of a list (a screening match, a
declared trip, a waiting event) stay on that row.

- **AT-125 (v3.21):** without the bank statement the home approval requires,
  the submission is refused; with it, the home officer sees the file and the
  destination does not (FR-APP-050).
- **AT-126 (v3.21):** renewing a chosen country adds one line for it; an id
  that is not renewable is refused (FR-APP-031).

## 6.31 Changes before deployment (v3.22)

**FR-APP-052 (P1):** Registration MUST ask for the password twice, on the web
and in the app, and MUST refuse two different ones.

**FR-APP-053 (P0):** A home country MUST refuse a passport that another of its
profiles holds: the same number with the same issuing country, or with the same
nationality whatever issuing country was typed. A passport that once passed an
identity check stays with that profile after it was replaced. The traveller is
told that the passport is already registered. Other home countries are not
asked. Another nationality MAY hold the same number.

**FR-APP-054 (P1):** The documents step MUST show each document once, as
required or optional, without naming the country that asks. The consent MUST
still name the countries that receive the traveller's data.

**FR-APP-055 (P0):** Going back in the guided application MUST keep what was
typed and show what was saved, passport number and expiry date included. Before
the identity check the expiry date of the saved passport MAY be corrected.

**FR-APP-056 (P1):** Travellers and officers MUST be able to view an uploaded
PDF, JPEG or PNG in the portal without downloading it. Only those three types
are shown in the page, and only on the portal's own pages.

**FR-APP-057 (P0):** Officers of the home and the destination country MUST see
the passport photo and the live photo of the identity check on the case, and the
selfie of each trip clearance (ADR-076). The consent MUST say so. Biometric
templates MUST NOT be sent. Opening a photo MUST be audited.

**FR-APP-058 (P1):** The trip clearance window is 7 days (168 hours) before
departure unless the country sets another. A departure outside it MUST be
refused with a message that says the window.

**FR-OPS-052 (P1):** The documents an officer asks for in an information request
MUST come from the country's lookup `information-documents`, followed by
"Additional document 1" to "5". The officer writes a note that says what is
needed. A document that is not in the list MUST be refused.

**FR-OPS-053 (P2):** After grant, refuse, request information, release and the
other actions that end the officer's turn, the portal MUST return to the list
the officer came from, with its filters, and confirm the action. After a claim
the officer stays on the case.

- **AT-127 (v3.22):** a second JOR profile cannot add a passport number a JOR
  profile holds, with JOR or another issuing country; a GBR profile can
  (FR-APP-053).
- **AT-128 (v3.22):** the officer of the destination sees two photos on the case
  and one per trip; the home officer sees the same trip photo; none is listed as
  a document (FR-APP-057).
- **AT-129 (v3.22):** an information request with a document outside the list is
  refused; with listed codes the traveller sees their names (FR-OPS-052).
- **AT-130 (v3.22):** a departure in 8 days is refused and one within 7 days is
  accepted, with the default window (FR-APP-058).

## 6.32 Identity reasons, one passport, waiting screen, country colours (v3.23)

**FR-APP-059 (P0):** A failed identity check MUST tell the traveller which check
failed and what to do. It MUST NOT say which personal detail differs from the
issuing country's record.

**FR-APP-060 (P0):** A profile MUST show one passport. Before the identity check
has passed the traveller MUST be able to correct and remove it. After that a
change is a new passport and MUST need a new identity check. A passport that
never passed a check MUST NOT stay reserved for the profile after it was
replaced or removed. Earlier passports MUST NOT appear in the application.

**FR-APP-061 (P1):** While the system works on an action, the portal MUST show a
waiting screen above everything else and MUST NOT accept another press or key.

**FR-APP-062 (P1):** An error message MUST disappear when the field is corrected
or the file is uploaded.

**FR-APP-063 (P1):** The traveller portal MUST wear the colours of its country,
and a service page the colours of the destination.

**FR-OPS-054 (P1):** The government portal MUST wear the colours of its country,
taken from the flag unless Country settings name others. Text MUST stay readable
(WCAG 2 AA contrast) in light and dark mode whatever colour is chosen.

**FR-INT-010 (P1):** An identity provider MAY return a reason code with an
outcome. The home service MUST store it with the evidence.

- **AT-131 (v3.23):** a passport number that is not on the register fails with
  the "no passport with this number" sentence; a registered number with another
  date of birth fails with the "other names or another date of birth" sentence
  and does not name the field (FR-APP-059).
- **AT-132 (v3.23):** a number typed with a space passes for the person on the
  register; a missing given name fails.
- **AT-133 (v3.23):** a mistyped passport is corrected, removed and added again
  before the check, and another profile can then add the mistyped number
  (FR-APP-060).
- **AT-134 (v3.23):** Escape and a click during a slow save change nothing; a
  form dialog under the waiting screen stays open with its fields (FR-APP-061).
- **AT-135 (v3.23):** new colours activated in Country settings appear in the
  officer portal and in the traveller portal of that country (FR-OPS-054).

## 6.33 The app's first screens, errors, waiting screen and opening (v3.24)

**FR-APP-064 (P0):** The app MUST open with "Please select your nationality".
Login and Create account MUST stay disabled until a nationality is selected, and
for a country that is not a member until the member country applied to is
selected. Each MUST open its own screen. Create account MUST offer only "Send me
a code", not a sign-in.

**FR-APP-065 (P1):** While the app waits for a service, it MUST show the waiting
screen with the VNTI mark above everything else and MUST NOT accept a press or
the Back key. It MUST NOT cover the passport chip reading or the face check.

**FR-APP-066 (P0):** Required fields MUST carry a red star. A missing or wrong
value MUST be named under its field, all at once, and the message MUST disappear
when the field is corrected.

**FR-APP-067 (P0):** A screen that cannot load MUST show the reason and "Try
again". When an action cannot reach the service, the app MUST say so, MUST keep
what the traveller entered, and MUST NOT repeat the action by itself. A timeout
MUST NOT end without a message.

**FR-APP-068 (P2):** The app MUST open with the animated VNTI mark on a cold
start and MUST stand still when the phone's animations are off.

**FR-APP-069 (P1):** Opening the app without a connection MUST NOT sign the
traveller out.

- **AT-136 (v3.24):** Login and Create account are disabled on a first start and
  enabled after a member nationality is selected; "Another country" enables them
  only after the second choice (FR-APP-064).
- **AT-137 (v3.24):** "Send me a code" on an empty form names every missing field
  under it and sends nothing; correcting a field removes its message; the screen
  has no Sign in button (FR-APP-064, FR-APP-066).
- **AT-138 (v3.24):** with the service stopped, "Send me a code" shows the error
  page, and the way back shows the values as typed (FR-APP-067).
- **AT-139 (v3.24):** during a slow request a press and the Back key change
  nothing (FR-APP-065).
- **AT-140 (v3.24):** a signed-in traveller opens the app in flight mode, sees the
  error page, turns the connection on, presses Try again and is still signed in
  (FR-APP-069).

## 6.34 One flow for the app and the traveller portal (v3.25)

**FR-APP-070 (P0):** The app MUST offer the same flow as the traveller portal:
the same steps, fields, checks, texts and warnings for registration, the guided
application, adding countries, renewal, payment, information requests, trips with
entry rights, the card, Your data and the profile. A change to the portal MUST be
made in the app in the same pull request, or the pull request MUST say why not.

**FR-APP-071 (P0):** Signed out, both MUST show only the public pages. Until the
first application is sent, both MUST show only the guided application, the member
countries, Your data, the language and sign out. Both MUST take this from the
service, not from what the browser or the phone remembers. A page that needs a
session MUST open after sign-in, unless FR-WLK-005 still blocks it.

**FR-APP-072 (P1):** Every password field MUST offer to show the password.

**FR-APP-073 (P0, temporary):** A traveller's password MUST have 8 to 128
characters with an upper case letter, a lower case letter, a number and a symbol.
Staff passwords MUST have 15 to 128 characters. Before deployment the traveller
minimum MUST return to 15 (O57).

**FR-APP-074 (P0):** A traveller MUST be able to say that the passport has no
chip and add a picture of its photo page. After a passed live face check the
profile MUST wait for an officer of the country that holds it. The officer MUST
see the picture, the typed details, the live photo and that no chip was read, and
MUST accept, ask for a new picture, or refuse, the last two with a note to the
traveller. Acceptance MUST NOT be recorded as a chip check.

**FR-APP-075 (P0):** The picture of the page MUST NOT be sent to a destination,
MUST be encrypted, and MUST be deleted when it cannot be used, when the passport
is refused, replaced or removed, and with the profile. Every opening MUST be
audited. A country that requires a chip MUST still refuse the application.

**FR-APP-076 (P1):** The app MUST open the payment page inside the app, return by
itself, and say that the payment is being confirmed until the service confirms it.

**FR-APP-077 (P1):** The app MUST be available in English and Arabic, right to
left for Arabic, starting in the language of the phone.

- **AT-141 (v3.25):** a session that ended shows no signed-in menu on any page; a
  new traveller sees the guided application and not Trips or Card (FR-APP-071).
- **AT-142 (v3.25):** a traveller password of 7 characters, or without a symbol,
  is refused by the portal, the app and the service; a staff password of 14
  characters is refused (FR-APP-073).
- **AT-143 (v3.25):** a passport without a chip needs the picture before the
  identity check; the profile waits; the officer asks for a new picture and the
  traveller reads the note on the passport step; after the new picture the officer
  accepts and the traveller can apply (FR-APP-074).
- **AT-144 (v3.25):** the destination's case shows "no chip" and the officer's
  check, and has no page picture (FR-APP-074, FR-APP-075).
- **AT-145 (v3.25):** in the app a traveller of a non-member registers, passes the
  five steps with every country ticked at first and the own country never offered,
  pays, buys an entry right and clears a trip (FR-APP-070, FR-APP-076).
- **AT-146 (v3.25):** on the emulator a signed-in traveller opens every page of the
  menu and switches to Arabic (FR-APP-071, FR-APP-077).

## 6.35 Country colours and the Potential countries page in the app (v3.26)

**FR-APP-078 (P1):** The app MUST wear the colours of the traveller's country as
the portal does (FR-APP-063): the country's chosen colours, else its flag's, with
readable text in light and dark. A service page MUST wear the colours of its
destination. Without a country the app has VNTI's colours.

**FR-APP-079 (P2):** The app MUST show the Potential countries page without
signing in, with the portal's data, sections, filters, sources and warnings.

- **AT-147 (v3.26):** for every country, and for chosen colours, the app's colours
  equal the portal's in light and dark; on the emulator the line in the flag's
  colours shows after the nationality is selected and after sign-in (FR-APP-078).
- **AT-148 (v3.26):** on the emulator the page opens from the first screen, lists
  the countries and opens one with its conclusions (FR-APP-079).

## 6.36 The app compared with the traveller portal (v3.27)

**FR-APP-080 (P1):** The app's first screen MUST show the notices the operator
publishes (FR-OPS-049) above the first step; the "How it works" page also names the
traveller's three rights over the data.

**FR-APP-081 (P1):** An application with an authorisation MUST show its number,
validity and signed credential in the app. The card shows its type and the codes of
the countries that granted. The profile shows the two identity photos themselves.

**FR-APP-082 (P1):** When a destination opens the payment of an entry right late, the
app MUST go to the payment page as soon as it is ready. A service page MUST show the
fees with and without expedited processing.

**FR-APP-083 (P2):** Settings MUST let the traveller change between light and dark;
before that, and when the choice equals the phone's own setting, the app follows the
phone.

- **AT-149 (v3.27):** a published warning shows on the app's first screen; without
  one, or without a connection, the screen is unchanged (FR-APP-080).
- **AT-150 (v3.27):** on the emulator a granted application shows its authorisation
  number and signed credential, and Settings changes to dark and back (FR-APP-081,
  FR-APP-083).

## 6.37 Operator content, the country's title, the printed card and Google Wallet (v3.28)

**FR-APP-084 (P1):** The app's first screen MUST show what the operator publishes for
the portal's home page: notices, title, text, steps and questions. The last content
stays available without a connection; before any, the built-in words show.

**FR-APP-085 (P1):** From the selection of the nationality, every page of the app MUST
show the title that country gave its portal, its name and its colours, and come from
that country's service. The traveller portal shows the same title. Without a title
both show VNTI.

**FR-APP-086 (P1):** On the web and in the app the traveller MUST be able to order the
printed card with a delivery address, once the card is issued and every country of the
application has decided. The profile's address is offered, not changed. A card is never
printed without an order. The traveller sees the state and address of each order.

**FR-APP-087 (P1):** What a print order holds, the address and passport number included,
MUST be encrypted at rest.

**FR-APP-088 (P2):** The Android app MUST offer to add the card to Google Wallet when
the home service is set up for it, after the traveller agrees to what Google receives.
The pass MUST NOT contain the passport number, birth date or photo.

- **AT-151 (v3.28):** published title, step and question show on the app's first
  screen; after selecting a country its title shows on the next page (FR-APP-084,
  FR-APP-085).
- **AT-152 (v3.28):** after a grant the card exists and nothing is printed; an order
  without address is refused; with one, the bureau receives it; a second order while
  one is open is refused (FR-APP-086, FR-APP-087).
- **AT-153 (v3.28):** without agreement no link is made; the pass shows the card number
  and not the passport number (FR-APP-088).

## 6.38 Clear chip reading and identity check results (v3.29)

**FR-APP-089 (P1):** While the app reads a passport chip it MUST show where to hold the
passport, what it is doing (find, open, read, check) and how far it is. A search without a
chip ends after 30 seconds and a read after 60 more; the app then says what happened and
offers another try. "No chip found", "the chip did not open" and "the connection was lost"
are different messages. A try that has ended MUST NOT stop a newer one.

**FR-APP-090 (P1):** NFC MUST be looked at again when the traveller returns to the app; with
NFC off the app opens the phone's setting.

**FR-APP-091 (P1):** On the web and in the app, a chip that did not pass MUST be named as the
cause, not the issuing country's register. The message tells apart a chip of another
passport number, a chip this country cannot check because certificates are missing, and a
signature that is not confirmed.

**FR-APP-092 (P1):** What an identity check found shows directly after that check. It MUST NOT
show again after the traveller went to another page or corrected the details.

**FR-APP-093 (P1):** After a passed identity check the review MUST open by itself. One button
gives the consent, submits and, where a fee is due, opens the payment.

**FR-APP-094 (P2):** The app MUST tell a face check service that answers with an error from one
that cannot be reached.

**FR-ADM-013 (P2):** The queue of the officer portal shows "Claim next" only while there is an
unclaimed case that the officer may take.

- **AT-154 (v3.29):** reading without a passport on the phone ends after 30 seconds with "No
  chip was found" and "Try again"; the second try reads the chip (FR-APP-089).
- **AT-155 (v3.29):** a chip with another number than the profile sends the traveller to step
  1; after the correction the message is gone (FR-APP-091, FR-APP-092).
- **AT-156 (v3.29):** the officer who takes the last open case no longer sees "Claim next"
  (FR-ADM-013).

## 6.39 The passport step, one name, and drafts (v3.30)

**FR-APP-095 (P1):** In the app, reading the passport MUST be a part of the first step,
apart from the live face check. A passport that was read MUST NOT be asked for again until
it is replaced, or its identity check did not come within 30 days. The chip gives the
name, date of birth, nationality, passport number, issuing country and expiry date.

**FR-APP-096 (P1):** The traveller MUST enter the name in one field, "Name as written in
passport", on the web and in the app. Officers see surname and given names apart. A name
the chip had to shorten MUST NOT fail the comparison when the full name begins with it.

**FR-APP-097 (P1):** The issuing country of the passport MUST NOT be asked. It is read from
the chip or the printed lines.

**FR-APP-098 (P1):** After at least one failed try to read the chip, or on a phone that
cannot read one, the app MUST offer a picture of the photo page. An officer of the country
that holds the profile then decides, as for a passport without a chip. Officers and
destinations MUST be able to tell "chip not read" from "no chip".

**FR-APP-099 (P1):** Where the country has the face service, the traveller MUST see the
photo found on the picture of the page before the selfie, and a picture without a face is
refused at once.

**FR-APP-100 (P2):** The app MUST show where the NFC antenna of this phone is, when the phone
reports it, and else the middle of its back. It vibrates when a chip is found or lost, and
names another place to try every 10 seconds. The search ends after 40 seconds (amends
FR-APP-089).

**FR-APP-101 (P1):** After an identity check that did not pass, only checks that stopped the
traveller MUST be named, and a difference in the name once.

**FR-APP-102 (P1):** An application that is not paid MUST show as a draft that the traveller
can pay, change or discard. A new application replaces it. Drafts are not in the officers'
queue. A payment for a discarded application: FR-APP-105 (amended v3.31).

**FR-APP-103 (P2):** In the app, viewing and deleting a file are icons with a description
for screen readers.

- **AT-157 (v3.30):** the chip is read once; the profile has its data; the selfie follows
  without another read (FR-APP-095, FR-APP-096).
- **AT-158 (v3.30):** no chip found: the picture of the page is offered; with it, the
  officer's case and the destination show "chip not read" (FR-APP-098).
- **AT-159 (v3.30):** a picture without a face is refused; with one, its photo shows
  (FR-APP-099).
- **AT-160 (v3.30):** an unpaid application is a draft and not in the queue; a second one
  replaces it (FR-APP-102).

## 6.40 Fees are not refundable (v3.31)

Decided by Ahmad on 29 December 2026 while testing the app on a phone; ADR-084.

**FR-PAY-025 (P0):** Fees MUST NOT be refundable. VNTI MUST NOT offer, ask for or record a
refund: no action, permission, route, provider call, status or report column.

**FR-PAY-026 (P0):** Money that a payment provider returns on its own (a double charge, a
technical error) is settled between the country and its provider, outside VNTI. An event
about it MUST be received and audited, and MUST NOT change the payment or the application.
Disputes and chargebacks stay as in FR-PAY-006.

**FR-PAY-027 (P1):** The settlement report MUST name a payment for an application that
stayed closed, so that a finance officer can act on it.

**FR-APP-104 (P1):** An application whose first fee is due MUST NOT be shown as submitted,
on the web and in the app. That the fee is not refundable is shown before every payment.

**FR-APP-105 (P1):** A payment that arrives after the traveller discarded the application
MUST open it again as paid. When the traveller has another application by then, the
discarded one stays closed (FR-PAY-027). The traveller is told by e-mail in both cases.

- **AT-161 (v3.31):** no refund can be asked for in the officer portal or through the API;
  the settlement and operator statements have no refund column (FR-PAY-025).
- **AT-162 (v3.31):** discard a draft, then pay it on the page that was still open: it is
  back, paid, and the officers see it (FR-APP-105).
- **AT-163 (v3.31):** replace a draft, then pay the first one: the second stays, and the
  settlement report lists the payment of the first (FR-APP-105, FR-PAY-027).

## 6.41 Claims, identity check per application, trip order (v3.32)

Decided by Ahmad on 29 December 2026 while testing the app on a phone; ADR-085 to ADR-088.

**FR-OPS-055 (P0):** Every action on a case MUST be refused to a person who does not hold its
claim, whatever their role. Reassigning and releasing a claim, a request to
another country, and suspending or revoking an authorisation do not need it.

**FR-APP-106 (P0):** A new application, also after a refusal or a discarded draft, and a
renewal MUST have a new identity check: chip and face. The home service MUST refuse them
without it.

**FR-APP-107 (P1):** Changing an unpaid application, coming back to it, and adding a country
MUST NOT ask for a second check. The traveller MAY repeat it. Typed details and documents are
filled in to be confirmed.

**FR-APP-108 (P1):** The Applications page (web and app) MUST show one entry per application
with its date, countries, one status and what waits for the traveller. The approvals per
country are on the application's own page.

**FR-APP-109 (P0):** A trip MUST pass its identity check before an entry right is asked for or
paid. After a failed check nothing is asked for, sent or paid.

**FR-APP-110 (P1):** A trip that passed and needs an entry right MUST wait in a state of its own
and MUST go for clearance by itself when the right is issued.

**FR-APP-111 (P1):** A waiting trip MUST end with a reason the traveller can read when the
right is not issued or the departure passes. A request that is still under way MUST be used
by the next trip of the same entry type instead of a second payment.

**FR-APP-112 (P1) (amended v3.33):** The app MUST offer sign out in My profile, and in Settings
before the first application, and MUST ask before it signs out.

**FR-APP-113 (P2):** Android's own dialogs in the app (calendar, clock) MUST use the app's
colours in the light and the dark theme.

- **AT-164 (v3.32):** a supervisor who has not claimed the case is refused each case action;
  after the claim it works; a trip held for an officer can be claimed (FR-OPS-055).
- **AT-165 (v3.32):** after a discarded draft, a new application is refused until chip and face
  were checked again; adding a country to it is not (FR-APP-106, FR-APP-107).
- **AT-166 (v3.32):** a trip with a failed selfie leaves no entry right. With a passed one it
  waits, is paid, and goes for clearance without another step (FR-APP-109, FR-APP-110).
- **AT-167 (v3.32):** a waiting trip whose departure passes shows the reason; the next trip
  uses the same request (FR-APP-111).
- **AT-168 (v3.32):** app on an emulator: the applications list opens one application, sign
  out asks first, the calendar's buttons are readable in light and dark (FR-APP-108, 112, 113).
## 6.42 Third list of the phone test (v3.33)

Decided by Ahmad on 29 December 2026 while testing the app and the officer portal; ADR-089.

**FR-APP-114 (P1):** The question whether the passport has a chip MUST be answered with pictures
of a cover with and without the chip symbol, in the web portal and the app. "I'm not sure" MUST
take the chip way first.

**FR-APP-115 (P0):** The picture of the passport page MUST be offered for a passport with a chip
only after a failed chip read of that passport in the same application.

**FR-APP-116 (P1):** The scan that fills in the passport details MUST say that its picture stays
on the phone. That picture MUST NOT be kept or sent.

**FR-APP-117 (P1):** The page of one application MUST show each country once, as a closed line
with its status, the home or primary country first. A line opens by itself only when that
country waits for the traveller.

**FR-APP-118 (P1):** "Add to wallet" MUST send the one-time code itself. The traveller MAY ask
for the code again.

**FR-APP-119 (P0):** The reason of an approval MUST NOT be given to the traveller. The reason of a
refusal is given unless the country switches it off. When it is off, the country MUST NOT send
the reason to the hosting country.

**FR-OPS-056 (P1):** The officer MUST see, while deciding, whether the traveller will read the
reason.

- **AT-169 (v3.33):** a country with the switch off refuses: the traveller's answers hold no
  reason, only the note; the officer still sees it (FR-APP-119).
- **AT-170 (v3.33):** a refusal that becomes a grant shows no reason (FR-APP-119).
- **AT-171 (v3.33):** a case older than any period keeps its content; with a period set it is
  removed, unless on hold (FR-AUD-004).
- **AT-172 (v3.33):** app on an emulator: the lines are closed, pressing one opens it, an unpaid
  one is open; sign out is only at the end of My profile (FR-APP-117, FR-APP-112).
- **AT-173 (v3.33):** app, real phone: after a failed read and a discarded draft, the new
  application asks for the chip first (FR-APP-115).

## 6.43 The officer's case page (v3.34)

Decided by Ahmad on 30 December 2026; ADR-090.

**FR-OPS-057 (P1):** The officer's case page MUST show the whole case in one view, in cards: applicant,
travel documents, employment, country rules, identity checks, security screening, answers and
questions, files and finances, risk level, decisions, history and travel. A card or a field
without data MUST be left out. The page MUST be usable from a phone to a wide screen.

**FR-OPS-058 (P1):** The page MUST show the steps of the case and list the points that need the
officer; each point MUST lead to its card.

**FR-OPS-059 (P1):** The page MUST show the bookings, airline events and border crossings that this
country's own feeds recorded on the case's authorisation, each on the trip it belongs to. It
MUST NOT calculate days of stay or judge the traveller from them, and it MUST say that an
airline event does not prove a crossing.

**FR-OPS-060 (P1):** The risk matrix MUST be shown as it was when the case was assessed. Where it was
not stored, the level and its reasons are shown without it.

**FR-OPS-061 (P1):** When the traveller changes the employer, the node MUST keep the earlier one,
encrypted, and show it to the officer. The page MUST show the status history of the
authorisation.

- **AT-174 (v3.34):** a case with an entry, an exit, an airline event and a booking shows them on one
  trip; entries used is one (FR-OPS-059).
- **AT-175 (v3.34):** the matrix is changed after the assessment; the case still shows the old one
  (FR-OPS-060).
- **AT-176 (v3.34):** after a change of employer the case shows the new and the earlier one
  (FR-OPS-061).
- **AT-177 (v3.34):** an authorisation is suspended and reinstated; History shows both with officer
  and reason (FR-OPS-061).
- **AT-178 (v3.34):** browser at 1920, 1440 and 420 pixels, light, dark and Arabic: nothing is cut
  off, nothing scrolls sideways, no empty card (FR-OPS-057).

## 6.44 Case work, trips, approvals, sign-in and the app (v3.35)

Decided by Ahmad on 30 December 2026; ADR-092 to ADR-096. Where this section differs from an earlier one, this one counts.

**FR-OPS-062 (P1):** Opening a case that waits for an officer MUST claim it for a person who may decide it, unless
somebody holds it or the person supervises. A claim MUST end after a period without activity that the country sets
(default 30 minutes), and the page MUST warn before. Opening another case MUST release one on which nothing was done.

**FR-OPS-063 (P1):** The officer who holds a case MUST be able to run its checks again with a reason, also after a failed
run. The new run MUST NOT ask the traveller anything, MUST NOT charge, and MUST end at an officer. Returning a run to a
chosen step and stopping a run are not offered.

**FR-OPS-064 (P1):** From the traveller's answer until the country decides or asks again, both sides MUST see
"Resubmitted". A question MUST take one answer only, and the traveller MUST be able to read it back.

**FR-OPS-065 (P2):** "Grant" MUST open with the reason "All requirements are met" only when nothing on the case speaks
against it. "Refuse" MUST NOT open with a reason.

**FR-OPS-066 (P0):** A trip with a finding MUST wait for an officer before the traveller is told to act. Without a
decision before the arrival day the traveller MUST see "No answer in time", which MUST NOT be shown as a refusal.

**FR-OPS-067 (P1):** Each trip MUST have a page of its own with what is needed to clear it and nothing else of the case.
The list MUST search by arrival day, with future days, and show the trips that need an officer first.

**FR-OPS-068 (P1):** A country MAY have its own national system asked whether the person has unpaid fines there. VNTI
MUST NOT collect, calculate or share fines, and a missing answer MUST be shown as "Not checked".

**FR-OPS-069 (P0):** Suspending, reinstating and revoking MUST follow the rule the country set for officers and for
supervisors: not allowed, needs a supervisor, at once. A request that waits MUST NOT change the approval. Nobody MUST
be able to agree to their own request, except where they may take the action alone. This amends FR-OPS-009.

**FR-OPS-070 (P0):** The traveller MUST be told when an approval is suspended, valid again or revoked, by e-mail and in
the portal and the app. A coming trip under an approval that is no longer valid MUST NOT read "Clear".

**FR-OPS-071 (P0):** Cases of the country's own citizens and of foreign applicants MUST have separate permissions to see
and to decide, enforced by the service everywhere. A case of a kind the person may not see MUST answer as not found.

**FR-OPS-072 (P0):** With its approval the home country MAY tell the chosen countries its risk level and a note to their
officers. Only the level MUST be sent, the consent MUST name it, the country MUST be able to switch it off, and it MUST NOT
change the destination's own assessment or be combined with it.

**FR-OPS-073 (P1):** Country settings MUST be grouped in tabs and saved as one version. The screening and the trip
workflow are chosen there; the application workflow is shown there. A trip workflow MUST NOT take a payment, issue a card
or start an identity session.

**FR-APP-120 (P1):** A traveller's sign-in MUST say whether the address is not registered in this country, the password is
wrong, or the account is locked and until when. Tries with unknown addresses MUST be limited per internet address. Staff
sign-in and "Forgot password" MUST keep one general answer. This amends FR-ID-002.

**FR-APP-121 (P1):** "Remember me" MUST be off by default. With it a sign-in lasts 30 days since its last use; without it
12 hours, and in the browser only until it is closed. It MUST NOT exist for staff.

**FR-APP-122 (P1):** The app MUST offer to open with the phone's fingerprint, face or screen lock. The stored sign-in MUST
be readable only after the phone confirmed the person, at the start and after five minutes in the background. A changed
fingerprint or face or a removed screen lock MUST lead to the password. It MUST NOT count as an identity check.

**FR-APP-123 (P1):** Registration MUST ask for the name as written in the passport and fill the profile with it. The
traveller can change it; the chip has precedence.

**FR-APP-124 (P2):** The chip step of the app MUST offer a guide with pictures, opened by itself the first time and
offered after a failed read.

**FR-APP-125 (P1):** Adding a country and starting an application MUST be on the applications page, web and app.

**FR-APP-126 (P1):** The card MUST show the holder's photo from the chip, else the live photo of the identity check, and MUST
stand at the top of the profile. The cut-out of a passport page MUST NOT be used. The photo MUST NOT leave for a phone wallet.

**FR-APP-127 (P0):** The trip form MUST show the passport of the approval, locked, and MUST require the traveller's
confirmation that they travel with it. The service MUST refuse a trip without it. A passport replaced later MUST take the
clearance away.

**FR-APP-128 (P2):** A country that charges nothing MUST show no fee and no total.

**FR-APP-129 (P1):** After an answer was sent, the country's line MUST close and say that it was sent. When sending fails it
MUST stay open with what was typed.

- **AT-179 (v3.35):** two officers open the same case; one holds it, the other reads. After 30 minutes without activity it
  is free (FR-OPS-062).
- **AT-180 (v3.35):** checks run again on a case with a cleared hit: the case comes back to the officer, the hit stays
  cleared, a low risk does not grant it (FR-OPS-063).
- **AT-181 (v3.35):** the traveller answers twice, also from two devices: one is taken, the other is refused; both sides read
  "Resubmitted" (FR-OPS-064).
- **AT-182 (v3.35):** a case with a failed check: Grant opens without a reason (FR-OPS-065).
- **AT-183 (v3.35):** a stay longer than allowed waits for an officer; confirmed with a reason, the traveller sees "Action
  needed" without the officer's text (FR-OPS-066).
- **AT-184 (v3.35):** a trip next month is found with the opening dates of the list (FR-OPS-067).
- **AT-185 (v3.35):** simulated system with an unpaid fine, without one and switched off: officer, clear, "Not checked"
  (FR-OPS-068).
- **AT-186 (v3.35):** an officer asks for a revocation: the approval stays valid until a supervisor agrees (FR-OPS-069).
- **AT-187 (v3.35):** suspend, reinstate, revoke: an e-mail in both languages and a message in web and app each time; the
  coming trip loses "Clear" and is checked again after the reinstatement (FR-OPS-070).
- **AT-188 (v3.35):** somebody with citizens only: a foreign case is in no list and its address answers "not found"
  (FR-OPS-071).
- **AT-189 (v3.35):** the destination's page shows the home country's level in its own card; with the switch off it says "Not
  shared"; the traveller sees neither (FR-OPS-072).
- **AT-190 (v3.35):** sign-in with an unknown address, a wrong password and five wrong passwords (FR-APP-120).
- **AT-191 (v3.35):** real phone: unlock with a fingerprint; add a fingerprint in the phone's settings; the app asks for the
  password (FR-APP-122).
- **AT-192 (v3.35):** card of a passport with a chip and of one without: chip photo, live photo (FR-APP-126).
- **AT-193 (v3.35):** trip without the box: refused; passport replaced after "Clear": "Passport changed, ask again"
  (FR-APP-127).
- **AT-194 (v3.35):** sending an answer without a network: the line stays open with the text (FR-APP-129).

## 6.45 Case page, trust store, trip dates and chip messages (v3.36)

Decided by Ahmad on 31 December 2026; ADR-097. Where this section differs from an earlier one, this one counts.

**FR-OPS-074 (P1):** Opening a case or a trip that waits MUST claim it for everyone who may decide it, supervisors and
administrators too, unless somebody holds it. Leaving the page MUST release it at once when nothing was done on it. This
amends FR-OPS-062.

**FR-OPS-075 (P1):** The case page MUST show each check once, with its result, the outcome of this country's rule and what was
found, in separate columns, and the technical detail on request. A check that needs a review MUST be marked, its group MUST come
first, and the count of points MUST lead to the first. Cards MUST be only as tall as their content. No overall score MUST be
shown. This amends FR-OPS-057 and FR-OPS-058.

**FR-OPS-076 (P1):** The page and both lists MUST say whether an application is new or a renewal, and the lists MUST filter by
it. A renewal's page MUST name the earlier approval with its number and dates.

**FR-OPS-077 (P0):** The home country MUST receive employment, address and phone of its own citizen with every application. The
traveller MUST give them before applying, and the consent MUST name them. "Not employed" is an answer.

**FR-OPS-078 (P1):** The page of an own citizen MUST show the countries applied to and whether they wait for this decision. It
MUST NOT show trips to those countries or their decisions.

**FR-ID-022 (P0):** A person with the permission MUST be able to put a CSCA certificate in use alone, after the page showed the
issuing state, fingerprint, validity and source. The other holders of the permission MUST be told. A certificate found by a
scheduled pull MUST NOT be used before one person puts it in use. This amends FR-ID-016.

**FR-APP-130 (P1):** The trip form MUST ask for the days of departure and arrival, without a time. A departure today MUST be
possible until that day has ended for the traveller.

**FR-APP-131 (P1):** After a failed chip read the app MUST say which it was: no chip found, another chip, details that do not
open the chip, found but not opened, or contact lost after opening. It MUST NOT say "no chip" when one was found.

**FR-APP-132 (P1):** Refused passport details MUST NOT count as a failed chip read. After three refusals the picture of the page
MUST be offered.

**FR-APP-133 (P0):** An error of the face service or of the connection MUST NOT close the app. The traveller MUST read what
happened and be able to try again.

- **AT-195 (v3.36):** a supervisor opens a case: it is theirs. They leave without doing anything: it is free. In a second tab it
  stays theirs (FR-OPS-074).
- **AT-196 (v3.36):** a case with a watchlist match and an unverified chip: both rows are marked and come first, the count is 2 and
  leads to the first (FR-OPS-075).
- **AT-197 (v3.36):** a renewal is found with Type "Renewal", and its page names the approval before it (FR-OPS-076).
- **AT-198 (v3.36):** apply without employment, then without phone and address: both refused with the field named; the home
  country gets both, a destination that did not ask gets neither (FR-OPS-077).
- **AT-199 (v3.36):** an own citizen's page before and after the decision: "Waiting for this decision", then "Sent" (FR-OPS-078).
- **AT-200 (v3.36):** a certificate is checked, then in use at once; a colleague gets the notification, the person does not; one
  from a scheduled pull waits (FR-ID-022).
- **AT-201 (v3.36):** a trip that departs today is accepted; yesterday is refused (FR-APP-130).
- **AT-202 (v3.36):** real phone: a wrong expiry date three times; the message names the details, the third time the picture of the
  page is offered (FR-APP-131, FR-APP-132).
- **AT-203 (v3.36):** the face service is stopped during a face check: a message with "Try again", the app stays open
  (FR-APP-133).

## 6.46 Fewer words, cities, trips, card, terms and the time to decide (v3.37)

Decided by Ahmad on 31 December 2026; ADR-098. Where this section differs from an earlier one, this one counts.

**FR-OPS-079 (P1):** The menu MUST show, for the person signed in, how many own citizens' cases, foreign applicants' cases and trips
wait for an officer and are free or claimed by them. The number MUST be marked when one of the cases is past its time to decide.

**FR-OPS-080 (P1):** The time to decide MUST stand still while the traveller has to answer a request for information.

**FR-OPS-081 (P1):** When the last quarter of the time begins, the officer who holds the case and the supervisors MUST be told; when it
is over, the supervisors MUST be told. Each once. A case MUST NOT be decided because its time is over.

**FR-OPS-082 (P1):** The history card MUST show the last steps in plain words and all of them on request. It MUST NOT run past the page.

**FR-OPS-083 (P1):** Each file of a case MUST show a small picture where one can be made, else the icon of its type. The picture MUST be
encrypted like the file and removed with it. Opening the file MUST be audited; seeing the small picture is not opening it.

**FR-OPS-084 (P1):** An officer MUST be able to request information on a home approval as on any other application.

**FR-APP-134 (P1):** On a phone the bottom bar MUST show the word of the open page only, and MUST give the name of every page to screen
readers.

**FR-APP-135 (P1):** The address form MUST ask the country first and the city second. A member country's city MUST be chosen from that
country's list, or typed after "My city is not in the list". The service MUST check it.

**FR-APP-136 (P1):** Trips MUST be shown as upcoming and past. A new trip MUST have its own page. Removing something MUST be asked first.

**FR-APP-137 (P0):** Cancelling a trip MUST reach the destination, whose officers MUST NOT go on seeing it as waiting or cleared.

**FR-APP-138 (P1):** The card MUST have two sides. Front: photo, flag and nationality, name in the order of the passport, number, end.
Back: the approved countries by name with their end. The page MUST NOT repeat them.

**FR-APP-139 (P1):** An end date MUST show the same day in every time zone and on every page.

**FR-APP-140 (P1):** The application page MUST offer a further country while there is one, else say that all are applied to, and MUST say
when renewal opens.

**FR-APP-141 (P0):** The consent MUST name the terms and the data and photos to share, with a link to the full text. The version agreed to
MUST be stored. An application that agreed to an older text MUST be refused until the traveller agrees to the new one.

**FR-APP-142 (P1):** The operator MUST be able to publish the terms, English required. Their version MUST change only with their text.

- **AT-204 (v3.37):** two officers: one claims a case; the other's number goes down by one, theirs stays (FR-OPS-079).
- **AT-205 (v3.37):** a case past its time: the number is red, the supervisors have one notice, the officer none, the case is
  undecided (FR-OPS-079, FR-OPS-081).
- **AT-206 (v3.37):** information is requested after 10 hours and answered after 34: the end moves by 24 hours (FR-OPS-080).
- **AT-207 (v3.37):** a PDF, a photo and a broken file: two pictures and one icon (FR-OPS-083).
- **AT-208 (v3.37):** Take action on a home approval offers Request information (FR-OPS-084).
- **AT-209 (v3.37):** phone in English and Arabic, light and dark: one word in the bar, every name read by a screen reader
  (FR-APP-134).
- **AT-210 (v3.37):** member country with a listed city, an unlisted city with and without the mark, and a non-member (FR-APP-135).
- **AT-211 (v3.37):** cancel a trip that waits for an officer: the traveller sees it under Past, the officer's number goes down, the
  destination shows Cancelled (FR-APP-136, FR-APP-137).
- **AT-212 (v3.37):** turn the card; the back lists the countries by name (FR-APP-138).
- **AT-213 (v3.37):** a phone in UTC+4 and one in UTC-5 show the same end date (FR-APP-139).
- **AT-214 (v3.37):** all countries applied to, all approved: the page says so and names the day renewal opens (FR-APP-140).
- **AT-215 (v3.37):** agree, publish new terms, submit: refused, read again, accepted (FR-APP-141).
- **AT-216 (v3.37):** publish the same terms with another title of the page: the version of the terms stays (FR-APP-142).

# 7. Business workflows

## 7.1 Traveller onboarding

1.  Traveller creates VNTI account.
2.  Traveller verifies email/phone. (v1.3: MFA setup deferred, see
    FR-ID-002 deviation.)
3.  Traveller enters profile information.
4.  Traveller adds travel document(s).
5.  System performs document capture and configured identity checks.
6.  Traveller completes biometric or KYC checks if required or
    voluntarily initiated.
7.  System records evidence and confidence, not a universal pass/fail.
8.  Profile becomes one of: incomplete, identity-pending,
    identity-verified, verification-expired, suspended, or
    correction-required.
9.  Traveller can browse destination products even if profile is not yet
    fully verified; application requirements determine whether
    submission is possible.

(v1.3, amended v1.5) Profile activation (chip read and face capture,
verified by the vetting country under FR-KYC-008; no deduplication
gallery) is done in the native mobile application, because remote face capture is
allowed only through the provider SDK in the app (FR-BIO-008). The web
portal serves every function after activation. This is the assumed
answer to review Q4, pending confirmation.

## 7.2 Destination-on-demand application

Example: traveller applies to Saudi Arabia first, then UAE later.

1.  Traveller opens destination catalogue.
2.  Traveller selects Saudi Arabia and a specific product.
3.  System loads Saudi Arabia's published application schema, fee,
    eligibility rules, evidence requirements, and workflow.
4.  System checks reusable evidence for validity, purpose, destination
    acceptance, and consent/legal basis.
5.  System asks for missing Saudi-specific evidence.
6.  Traveller completes Saudi application.
7.  System displays Saudi fee and terms.
8.  Traveller pays Saudi fee through Saudi-configured payment
    provider/treasury route.
9.  Payment is confirmed server-to-server.
10. Saudi application is submitted and enters Saudi workflow.
11. Saudi officers assess it and may request additional information.
12. Saudi authority approves, rejects, or otherwise disposes of the
    application.
13. If approved, Saudi issues a destination-specific authorisation and
    signed credential claim.
14. Later, traveller selects UAE.
15. System creates a new UAE application, with a separate application
    ID, fee, policy version, and workflow.
16. UAE decides which previous evidence it accepts and what new evidence
    it requires.
17. Traveller pays UAE fee.
18. UAE performs its own assessment.
19. Saudi officers cannot access the UAE case; UAE officers cannot
    access the Saudi case.
20. Traveller's wallet can display both destination authorisations, each
    with its own validity and status.

## 7.3 Cross-country evidence request

Since v3.6 (ADR-066) the request and the answer go directly between the
requesting and the providing node, each signed by its sender; the
traveller's hosting country is not involved (FR-OPS-013, FR-OPS-014).

1.  A destination workflow identifies a specific evidence requirement.
2.  The workflow creates a purpose-bound exchange request.
3.  Request includes destination, application ID, subject pseudonymous
    reference, requested attestation type, purpose, legal
    basis/agreement reference, fields requested, expiry, and nonce.
4.  Source country validates the requester's identity, agreement,
    purpose, scope, and subject matching authority.
5.  Source country accepts, rejects, or requests clarification.
6.  If accepted, source country returns a signed attestation or
    permitted data.
7.  Destination validates signature, issuer trust, validity, and scope.
8.  Request/response is audited by both parties.
9.  No general database search is enabled.

## 7.4 Financial verification workflow

1.  Country policy determines whether financial verification is
    required.
2.  Traveller provides bank statement, payslip, salary certificate,
    sponsor documents, or authorised bank connection.
3.  Document service classifies file and performs OCR/extraction.
4.  Extraction returns fields with confidence and provenance.
5.  Validation engine checks arithmetic, date coverage, currency
    consistency, and completeness.
6.  Authenticity analysis checks available integrity signals.
7.  Financial analysis calculates policy-specific indicators.
8.  Low confidence, suspicious manipulation, or inconsistent records
    route to a human review task.
9.  Destination receives only the fields/assertions it is authorised to
    see.
10. The decision records policy version, evidence references, officer,
    and explanation.

## 7.5 Movement and compliance workflow

Since v3.6 (ADR-064) only the border entry event intake remains; the
reconciliation and compliance steps below are withdrawn.

1.  Airline/API/PNR sources send expected passenger and itinerary data
    under authorised agreements.
2.  VNTI stores expected movement separately from actual movement.
3.  National border systems send entry/exit events.
4.  VNTI validates source authentication, schema, and idempotency key.
5.  Movement event is stored with source and correction state.
6.  Reconciliation engine compares expected and actual events.
7.  Unmatched or contradictory events become discrepancies, not
    violations.
8.  Compliance engine evaluates stay periods using destination-specific
    rules.
9.  A possible overstay is marked provisional/inconclusive until
    authoritative evidence and applicable review requirements are
    satisfied.
10. Confirmed compliance findings are stored with source, decision
    authority, legal rule, and effective dates.
11. Travel Compliance Attestation includes jurisdiction coverage and
    data completeness.

## 7.6 Renewal and passport replacement

1.  Traveller starts renewal or passport replacement.
2.  Existing profile and evidence are loaded.
3.  System determines which evidence remains valid and which must be
    refreshed.
4.  (amended v1.2) Authorisations bound to the replaced document move
    to "requires re-link" (FR-ID-017) unless destination policy allows
    automatic transfer; the destination confirms the new binding.
5.  A new document is added; the old document remains in history with
    status superseded/expired/revoked.
6.  Destination authority reviews any required identity continuity or
    authorisation update.
7.  Credential is reissued or superseded.
8.  All changes are audited.
9.  (v1.4) Before an authorisation expires the traveller is reminded
    and can renew it in one step (FR-PRG-009); the renewal is a new
    application that the destination decides again.

## 7.7 Suspension and revocation

1.  Authorised country officer or source authority initiates a
    suspension/revocation request.
2.  System requires reason, authority, scope, and effective time.
3.  Dual approval is required for configured critical actions.
4.  Credential status is updated and a signed status event is issued.
5.  Border verification endpoint returns current status or a controlled
    offline status.
6.  Traveller is notified where legally permitted.
7.  Reinstatement requires a new authorised action and audit.
8.  (v1.2) Annulment follows the same steps but records that the
    authorisation is void from issue; it is distinct from revocation
    (FR-CRE-006).
9.  (v1.2) Re-screening during validity never triggers steps 1 to 4
    automatically; it creates a review task (FR-SEC-010).

------------------------------------------------------------------------

# 8. Workflow engine requirements

**AMAN reuse requirement:** VNTI must not assume it needs a new workflow engine. The existing AMAN dynamic workflow engine is the primary candidate for reuse or extraction. Claude Code must inspect its definition model, execution runtime, persistence, versioning, conditional branching, parallel execution, timers, human tasks, external actions, retries, audit trail, and authoring UI. It must then demonstrate how the engine can support VNTI destination-specific workflows, isolated country configuration, workflow version pinning per application, and safe execution of untrusted/external integration outcomes. If gaps exist, prefer extending the engine through explicit generic extension points over building a second workflow platform. Do not modify AMAN itself as part of VNTI implementation unless explicitly authorised.

The workflow engine is a core platform capability. It should follow the
flexible workflow approach used in AMAN-style systems, without
hardcoding each country's journey.

## 8.1 Supported workflow elements

-   Start/end.
-   Sequential action.
-   Parallel branch/join.
-   Conditional branch.
-   Human task.
-   External service call.
-   Evidence/document request.
-   Wait for callback.
-   Timer/deadline.
-   Retry with bounded policy.
-   Escalation.
-   Sub-workflow.
-   Decision evaluation.
-   Manual override with authorisation.
-   Suspend/resume/cancel.
-   Compensation action for reversible external operations.

## 8.2 Workflow design rules

-   Workflow definitions are versioned and immutable after publication.
-   Each application stores the workflow definition version used.
-   Workflow transitions are persisted.
-   External calls are idempotent.
-   Long-running workflows survive application restart and deployment.
-   Human tasks have assignment, queue, due date, SLA, priority, and
    escalation.
-   A workflow cannot silently skip a mandatory legal check.
-   Workflow execution must be observable and explainable.
-   Workflow engine must not become a general-purpose programming
    language. Use a constrained declarative definition.

## 8.3 Illustrative country workflow

``` yaml
workflow:
  code: DESTINATION_PRE_CLEARANCE
  version: 1
  steps:
    - id: validate_submission
      type: system
      action: application.validate

    - id: identity_assurance
      type: system
      action: identity.assess

    - id: parallel_checks
      type: parallel
      branches:
        - security_screening
        - financial_assessment
        - travel_compliance
        - national_checks

    - id: resolve_possible_matches
      type: human_task
      condition: "security.possible_match == true"

    - id: policy_evaluation
      type: decision
      action: destination_policy.evaluate

    - id: final_review
      type: human_task
      condition: "policy.requires_human_decision == true"

    - id: issue_authorisation
      type: system
      condition: "decision == APPROVED"
      action: credential.issue
```

This is illustrative. Claude Code must implement a typed workflow schema
and validator rather than evaluating arbitrary user-supplied code.

## 8.4 Business activities called from workflows (v1.2)

The following checks are implemented as business activities in the
destination's National Node and invoked as workflow steps, so each
destination decides whether, when and in what order they run:

-   ePassport chip verification (FR-ID-015).
-   Sanctions and watchlist screening (FR-SEC-009).
-   Lost and stolen document check through the national NCB (FR-SEC-011).
-   Automated grant evaluation (FR-APP-016).
-   Re-screening, started by a scheduled trigger as a new review
    workflow (FR-SEC-010).

The following are platform or data-model capabilities, not workflow
steps: trust registry and verifier registry (FR-ID-016, FR-CRE-011),
per-destination subject identifiers (FR-ID-018), carrier boarding check
(FR-CRE-012), passport binding and authorisation lifecycle (FR-ID-017,
FR-CRE-006), disclosure log (FR-AUD-011), credential profile
(FR-CRE-008), provider registry and processing locations (FR-KYC-007).

## 8.5 Workflow authoring (v2.1)

**FR-WFA-001 (P1):** The government portal MUST offer a canvas
designer for a product version's workflow, built from the node's step
catalogue, with validation while the author edits (ADR-038).

**FR-WFA-002 (P1):** Conditions MUST be a typed tree of rules on known
facts (no code). Branch steps MUST support several cases and an else
route.

**FR-WFA-003 (P1):** A human task MUST be able to restrict the officer's
outcomes, optionally by condition, and set a due time. The node MUST
refuse an outcome the step does not allow.

**FR-WFA-004 (P1):** HTTP steps MUST call only named connections from
deployment configuration on allowlisted hosts; notification steps MUST
use the notification templates. No secret MAY appear in a definition.

**FR-WFA-005 (P1):** Reusable blocks MUST be versioned, approved by two
people and copied into a product version when it is submitted.

**FR-WFA-006 (P1):** An author MUST be able to dry-run a version against
a synthetic case without writing anything except an audit entry, and
staff MUST be able to list and view workflow runs. Submitting a version
MUST carry a change note.

------------------------------------------------------------------------

# 9. Architecture and technology baseline

## 9.1 Architectural approach

**AMAN-informed approach:** before selecting the final VNTI solution structure, inspect AMAN and identify reusable building blocks. The VNTI architecture remains a modular monolith for the initial product, with
independently deployable background workers and integration adapters
where justified.

Do not begin with a large microservice fleet. The initial product has
substantial domain complexity and uncertain national integration
constraints. A modular monolith reduces operational overhead while
preserving boundaries. Extract a module into a separate service only
when there is a demonstrated need for independent scaling, security
isolation, deployment cadence, or country residency.

## 9.1.1 AMAN reference architecture and reuse strategy

AMAN is the primary internal reference for implementation patterns and existing capabilities. Claude Code must inspect the actual source rather than infer its architecture from product documentation or naming. The following areas must be assessed at minimum:

| AMAN capability | VNTI treatment | Required assessment |
|---|---|---|
| Authentication/login | Prefer reuse or extraction | OIDC/OAuth support, account lifecycle, MFA, password/session handling, external identity providers, tenant/country context, secure recovery, audit |
| Authorisation/RBAC/ABAC | Prefer reuse/adapt | Permission model, resource scoping, policy evaluation, country boundaries, service-to-service identities, default-deny behaviour |
| Dynamic workflow engine | Strong reuse candidate | Definition schema, runtime, versioning, persistence, branching, parallel checks, timers, manual tasks, retries, compensation, audit, migration |
| Risk matrix | Reuse/adapt as assessment capability | Dimensions, scoring/decision rules, explainability, policy versioning, evidence provenance, human review, overrides, threshold configuration |
| Policy Studio | Reuse/adapt if present | Country-level configuration, approvals, publication, version pinning, rollback, simulation and testing |
| UI design system | Prefer reuse of visual language/components | Svelte/Tailwind versions, tokens, components, accessibility, RTL/localisation, responsive patterns |
| Audit and operational logging | Prefer reuse/adapt | Immutable or tamper-evident audit, actor/resource/purpose, retention, correlation, sensitive-data redaction |
| Integration framework | Reuse/adapt where generic | Adapter contracts, secrets, retries, timeouts, idempotency, health, circuit breakers, mapping/versioning |
| Shared .NET foundation | Reuse selectively | Service base, validation, exception handling, API conventions, NHibernate conventions, telemetry, testing |
| Deployment/CI templates | Reuse/adapt | Container hardening, Helm, secrets, environment promotion, migrations, rollback, observability |

### Reuse constraints

1. VNTI MUST have its own source repository (or a clearly isolated VNTI project boundary in an explicitly approved repository), database, configuration, secrets, deployment pipeline, and environments. The default recommendation is a separate VNTI repository.
2. AMAN MUST remain unchanged by default. VNTI work must not introduce regressions, new dependencies, or domain changes into AMAN. Any shared-library extraction or AMAN modification requires explicit approval and a separate impact assessment.
3. Do not copy AMAN's entire codebase into VNTI. Reuse only specific components with understood ownership, dependencies, tests, and security properties.
4. Prefer extracting generic capabilities into versioned shared packages only when the boundary is genuinely stable and both products benefit. Avoid creating a shared package for a single call site or a speculative abstraction.
5. If direct package extraction is not practical, implement a VNTI-owned adapter or a clean-room VNTI implementation informed by AMAN behaviour. Do not create hidden database sharing between products.
6. AMAN-specific concepts (airport, eGate, passenger inspection, national border workflow, AMAN roles, or AMAN database entities) MUST NOT leak into VNTI domain models unless a documented VNTI requirement needs them.
7. VNTI country isolation and federated data sovereignty take precedence over any AMAN tenancy assumptions. A reused capability must pass VNTI's country-isolation tests.
8. The existing AMAN risk matrix must be treated as configurable decision support. VNTI must preserve separate evidence dimensions and destination policy outcomes; it must not collapse all evidence into a universal threat score or global non-threat label.
9. Reuse does not waive security review, dependency scanning, licence review, test coverage, threat modelling, or documentation.

### Required AMAN assessment deliverables

Before Milestone 0 implementation approval, produce:
- `docs/aman-reference/aman-repository-assessment.md` — repository structure, technology versions, modules, dependencies, build/test instructions, and architectural conventions.
- `docs/aman-reference/aman-capability-matrix.md` — capability-by-capability reuse/adapt/reimplement/reference-only decision with evidence.
- `docs/aman-reference/aman-workflow-assessment.md` — workflow schema/runtime assessment and VNTI gap analysis.
- `docs/aman-reference/aman-risk-matrix-assessment.md` — current risk-matrix model, explainability, and VNTI adaptation design.
- `docs/aman-reference/aman-identity-access-assessment.md` — authentication, authorisation, roles, permissions, and country-context gaps.
- `docs/architecture/aman-vnti-boundary.md` — approved dependency direction and separation rules.
- ADRs for every material reuse, extraction, or reimplementation decision.

The assessment must identify exact source projects/classes/packages and their dependencies, but must not paste large source files into the SRS or duplicate source code in documentation.

### Preferred dependency direction

`VNTI application/domain modules -> VNTI-owned interfaces -> selected reusable generic packages/adapters`. VNTI domain logic must not depend on AMAN database schemas, AMAN web applications, or AMAN-specific service APIs. If a shared service is selected, it must expose a documented, versioned contract and enforce VNTI tenant/country/purpose context.

## 9.2 Technology stack

  -----------------------------------------------------------------------
  Layer                               Baseline
  ----------------------------------- -----------------------------------
  Backend                             .NET 10, C# 14

  Architecture                        Clean Architecture / Service
                                      Architecture

  Domain                              Explicit domain models, properties
                                      and factories; business rules in
                                      application/domain services

  ORM                                 NHibernate with custom
                                      automapping/mapping conventions

  Database                            PostgreSQL

  Search                              OpenSearch, only for approved
                                      searchable data

  Cache                               Redis

  Messaging                           Kafka

  Frontend                            SvelteKit, TypeScript, Tailwind CSS
                                      4

  Authentication                      VNTI token service (adapted AMAN
                                      login), RS256 per deployment with
                                      JWKS; OIDC and national identity
                                      federation deferred (v1.3, ADR-020)

  Authorisation                       RBAC plus ABAC/policy enforcement

  APIs                                REST/JSON, OpenAPI, signed webhooks

  Cryptography                        TLS 1.2+ (prefer TLS 1.3), mTLS for
                                      government integrations, managed
                                      signing keys

  Deployment                          Kubernetes, Helm

  Observability                       OpenTelemetry, metrics, logs,
                                      traces, Grafana-compatible stack

  CI/CD                               Azure DevOps

  File storage                        S3-compatible/object storage with
                                      country-scoped encryption and
                                      retention controls

  Secrets                             External secret manager / KMS / HSM
                                      where required
  -----------------------------------------------------------------------

Architecture constraints: - Do not introduce CQRS or mediator
libraries. - Do not use EF Core. - Do not generate NHibernate mappings
at runtime from arbitrary domain metadata. - Use explicit mapping
conventions and reviewable mapping configuration. - Do not put business
rules in controllers or entities. - Keep domain models free from
infrastructure dependencies. - Avoid speculative abstractions and
unnecessary design patterns. - Use
Strategy/Factory/Specification/Decorator only when there is a concrete
variability or extension requirement. - Prefer direct APIs for
synchronous request/response; use Kafka for asynchronous events and
long-running integrations.

## 9.3 Logical modules

1.  Identity & Access.
2.  Traveller Profile.
3.  Identity Verification.
4.  Biometric Assurance.
5.  KYC integration (per country, v1.6).
6.  Security & Intelligence.
7.  Financial Document Intelligence.
8.  Destination Catalogue.
9.  Application Management.
10. Payment & Settlement.
11. Workflow Engine.
12. Policy Studio / Assessment Engine.
13. Evidence & Document Management.
14. Credential & Authorisation.
15. Federated Exchange Gateway.
16. Movement Intelligence.
17. API/PNR Integration.
18. Immigration Compliance.
19. Notification Service.
20. Audit & Governance.
21. Country Administration.
22. Platform Operations and Reporting.

## 9.4 Suggested solution structure

The final structure must be reconciled with AMAN conventions after the repository assessment. Do not impose this tree if AMAN already has a better-proven convention; document any deviation. Reuse must remain explicit and must not cause VNTI to reference AMAN application projects directly.

``` text
src/
  Vnti.Domain/
    Identity/
    Travellers/
    Evidence/
    Applications/
    Destinations/
    Payments/
    Assessments/
    Authorisations/
    Credentials/
    Movement/
    Compliance/
    Federation/
    Shared/

  Vnti.Application/
    Travellers/
    IdentityVerification/
    Applications/
    Destinations/
    Payments/
    Assessments/
    Workflows/
    Credentials/
    Federation/
    Movement/
    Compliance/
    Reporting/

  Vnti.Infrastructure/
    Persistence/
      NHibernate/
      Mappings/
      Repositories/
    Messaging/
    Cache/
    Search/
    ObjectStorage/
    Cryptography/
    Observability/

  Vnti.Integrations/
    Contracts/
    Kyc/
    Biometrics/
    DocumentVerification/
    SecurityScreening/
    Financial/
    Payments/
    ApiPnr/
    BorderControl/
    Notifications/
    Simulators/

  Vnti.Api/
  Vnti.Workers/
  Vnti.Web/
  Vnti.Admin.Web/

tests/
  Vnti.UnitTests/
  Vnti.IntegrationTests/
  Vnti.ArchitectureTests/
  Vnti.ContractTests/
  Vnti.SecurityTests/
  Vnti.EndToEndTests/

deploy/
  helm/
  environments/
  observability/
  scripts/

docs/
  architecture/
  adr/
  api/
  operations/
  security/
  workflows/
  country-onboarding/
```

This is a starting structure. Claude Code must not create an assembly
for every small feature. Keep the number of projects manageable.

## 9.5 Country isolation model

The system must support two deployment patterns:

**Pattern A --- Dedicated national deployment** - Country operates its
own VNTI national instance. - Country data and encryption keys remain in
its approved environment. - Instance connects to the shared VNTI
exchange using mTLS and signed messages. - Best for strict sovereignty,
residency, and government security requirements.

**Pattern B --- Shared platform with logical national isolation** -
Country data stored in a shared platform environment but partitioned by
country. - Every query is scoped to an authenticated country context. -
Database row-level security may be used as defence-in-depth, not as the
only control. - Country-specific encryption keys, object-storage paths,
search indexes, and cache namespaces. - Requires formal security
approval by each country.

The product must support both; do not hardcode a single tenancy model.

## 9.6 Data access enforcement

Country identity is derived from authenticated service/user claims and
server-side grants, never from a caller-supplied `countryId` alone.

Every country-scoped operation must enforce: - Authenticated
principal. - Country membership. - Role and action permission. -
Resource country ownership. - Purpose and application binding where
cross-border access is requested. - Data classification. - Field-level
disclosure policy.

Search indexes and caches must enforce the same country scoping. A
global search endpoint must not exist for national case data.

## 9.7 Messaging and event contracts

Use versioned event envelopes:

``` json
{
  "eventId": "uuid",
  "eventType": "Application.Submitted",
  "schemaVersion": 1,
  "occurredAt": "2026-12-14T10:00:00Z",
  "producer": "vnti.application",
  "countryCode": "SA",
  "aggregateType": "DestinationApplication",
  "aggregateId": "uuid",
  "correlationId": "uuid",
  "causationId": "uuid",
  "dataClassification": "restricted",
  "payload": {}
}
```

Requirements: - Event IDs are unique. - Consumers are idempotent. -
Event schemas are versioned. - Sensitive payloads are minimised; use
secure references where possible. - No raw biometric templates or bank
statements in Kafka messages. - Failed messages go to a controlled
dead-letter process with redaction and replay controls. - Events that
cross countries are signed and transmitted through the federation
gateway, not broadcast to all tenants.

------------------------------------------------------------------------

# 10. Initial data model

The following is a conceptual model, not a final SQL migration. Use
UUID/ULID identifiers, UTC timestamps, explicit country ownership, and
immutable history where appropriate.

## 10.1 Core entities

-   `Traveller`
-   `TravellerAccount`
-   `TravellerContact`
-   `TravellerIdentity`
-   `TravelDocument`
-   `IdentityLink`
-   `VerificationSession`
-   `VerificationEvidence`
-   `BiometricAttestation`
-   `KycCheck`
-   `ConsentRecord`
-   `EvidenceArtifact`
-   `EvidenceAssertion`
-   `EvidenceSource`
-   `DestinationCountry`
-   `DestinationApplicationProduct`
-   `DestinationPolicy`
-   `DestinationPolicyVersion`
-   `ApplicationSchemaVersion`
-   `DestinationApplication`
-   `ApplicationEvidence`
-   `ApplicationStatusHistory`
-   `ApplicationTask`
-   `ApplicationDecision`
-   `Assessment`
-   `AssessmentFinding`
-   `ScreeningMatch`
-   `FinancialAnalysis`
-   `FinancialTransactionExtract`
-   `WorkflowDefinition`
-   `WorkflowDefinitionVersion`
-   `WorkflowInstance`
-   `WorkflowExecution`
-   `WorkflowTask`
-   `FeeSchedule`
-   `PaymentOrder`
-   `PaymentTransaction`
-   `SettlementBatch`
-   `DestinationAuthorisation`
-   `Credential`
-   `CredentialStatusEvent`
-   `FederationAgreement`
-   `FederationRequest`
-   `FederationResponse`
-   `TrustedIssuer`
-   `SigningKeyReference`
-   `ExpectedMovement`
-   `AirlineOperationalEvent`
-   `ActualBorderMovement`
-   `MovementDiscrepancy`
-   `StayCalculation`
-   `ComplianceFinding`
-   `TravelComplianceAttestation`
-   `AuditEvent`
-   `Notification`
-   `CountryUser`
-   `Role`
-   `Permission`
-   `CountryIntegrationConfiguration`

## 10.2 Key database rules

-   All country-owned records have `country_id` or an explicit
    owner/source country.
-   `traveller_id` is opaque and not a passport number.
-   Passport/document numbers are encrypted or tokenised; use a keyed
    HMAC for exact matching only where authorised.
-   Do not use unsalted plain hashes of passport numbers.
-   Sensitive document files use object storage with encryption and
    scoped access.
-   Evidence records are immutable; corrections create a new version and
    supersession link.
-   Application submission snapshot is immutable.
-   Workflow and policy versions are immutable after publication.
-   Payment ledger entries are append-only; never overwrite financial
    history.
-   Movement events are append-only with correction/reversal events.
-   Audit events are append-only and tamper-evident.
-   Retention is configured by data category, country, and legal
    agreement.
-   Avoid a global OpenSearch index containing raw cross-country
    passenger information.
-   (v1.5, v1.6) No store holds a face gallery or biometric templates;
    identity and biometric checks run in the vetting country's or
    destination's own systems (FR-KYC-008 to FR-KYC-010).
-   (v1.2, v1.6) The mapping between the VNTI Traveller ID and each
    destination-specific subject identifier exists only in the
    traveller's home service.
-   (v1.6) No operator-run store exists: each country's home service and
    node keep their own databases, and the member directory holds keys
    and addresses only (2.6).

## 10.3 Example relational constraints

-   Unique `(country_id, application_number)`.
-   Unique payment provider transaction ID within provider/account
    scope.
-   Unique `(source_system, source_event_id)` for movement event
    idempotency.
-   Unique credential ID.
-   Unique active signing key identifier per issuer/key purpose.
-   Foreign keys enforce application-to-destination and
    authorisation-to-application relationships.
-   Cross-country references use opaque IDs and signed attestations, not
    direct foreign keys into another country's private schema.

------------------------------------------------------------------------

# 11. API specification baseline

All endpoints must be versioned under `/api/v1`. Use standard HTTP
semantics, Problem Details for errors, pagination, correlation IDs, and
OpenAPI.

## 11.1 Traveller APIs

``` text
POST   /api/v1/travellers
GET    /api/v1/travellers/me
PATCH  /api/v1/travellers/me
POST   /api/v1/travellers/me/documents
GET    /api/v1/travellers/me/documents
POST   /api/v1/travellers/me/verification-sessions
GET    /api/v1/travellers/me/evidence
GET    /api/v1/travellers/me/credentials
POST   /api/v1/travellers/me/consents
GET    /api/v1/travellers/me/consents
POST   /api/v1/travellers/me/data-correction-requests
```

## 11.2 Destination catalogue and applications

``` text
GET    /api/v1/destinations
GET    /api/v1/destinations/{countryCode}/products
GET    /api/v1/destinations/{countryCode}/products/{productCode}
POST   /api/v1/destinations/{countryCode}/applications
GET    /api/v1/applications/{applicationId}
PATCH  /api/v1/applications/{applicationId}/draft
POST   /api/v1/applications/{applicationId}/submit
POST   /api/v1/applications/{applicationId}/withdraw
GET    /api/v1/applications/{applicationId}/requirements
POST   /api/v1/applications/{applicationId}/evidence
POST   /api/v1/applications/{applicationId}/responses
GET    /api/v1/applications/{applicationId}/timeline
```

## 11.3 Payment APIs

``` text
POST   /api/v1/applications/{applicationId}/payment-orders
GET    /api/v1/payment-orders/{paymentOrderId}
POST   /api/v1/payments/webhooks/{providerCode}
GET    /api/v1/countries/{countryCode}/finance/settlements
```

A payment order must be created from server-side destination
configuration. The caller cannot supply an arbitrary amount or merchant
account.

## 11.4 Officer APIs

``` text
GET    /api/v1/officer/queues
GET    /api/v1/officer/applications/{applicationId}
POST   /api/v1/officer/applications/{applicationId}/assign
POST   /api/v1/officer/applications/{applicationId}/request-information
POST   /api/v1/officer/applications/{applicationId}/findings
POST   /api/v1/officer/applications/{applicationId}/decisions
POST   /api/v1/officer/applications/{applicationId}/escalate
POST   /api/v1/officer/applications/{applicationId}/reconsider
```

Every officer endpoint must enforce the destination country boundary.

## 11.5 Federation APIs

``` text
POST   /api/v1/federation/requests
GET    /api/v1/federation/requests/{requestId}
POST   /api/v1/federation/requests/{requestId}/approve
POST   /api/v1/federation/requests/{requestId}/reject
POST   /api/v1/federation/responses
GET    /api/v1/federation/trust/issuers
GET    /api/v1/federation/trust/keys
```

Federation endpoints require mTLS, signed payloads, replay protection,
trusted issuer validation, purpose and agreement validation, and
complete audit.

## 11.6 Credential APIs

``` text
GET    /api/v1/credentials/{credentialId}
POST   /api/v1/credentials/verify
GET    /api/v1/credentials/{credentialId}/status
POST   /api/v1/countries/{countryCode}/authorisations/{id}/suspend
POST   /api/v1/countries/{countryCode}/authorisations/{id}/revoke
```

The verification API should return only the claims the verifier is
authorised to see.

## 11.7 Movement APIs

``` text
POST   /api/v1/integrations/{sourceCode}/api-passengers
POST   /api/v1/integrations/{sourceCode}/pnr-records
POST   /api/v1/integrations/{sourceCode}/airline-events
POST   /api/v1/integrations/{sourceCode}/border-movements
GET    /api/v1/countries/{countryCode}/movement/discrepancies
GET    /api/v1/countries/{countryCode}/compliance/findings
POST   /api/v1/countries/{countryCode}/compliance/attestations
```

The source must be authenticated and authorised for the country and data
type. API/PNR and actual border movement must not be merged into one
event type.

## 11.8 API conventions

-   Use `Idempotency-Key` for create/payment/webhook operations where
    applicable.
-   Use `X-Correlation-ID` or trace context.
-   Return `202 Accepted` for asynchronous work.
-   Return `409 Conflict` for invalid state transitions.
-   Return `403 Forbidden` for cross-country access attempts.
-   Return `404 Not Found` where resource disclosure itself is sensitive
    and policy requires non-disclosure.
-   Use rate limits and abuse protection.
-   Never expose provider secrets or internal stack traces.
-   Use DTOs distinct from persistence/domain models.
-   Validate every inbound DTO.

------------------------------------------------------------------------

# 12. Security requirements

## 12.1 Identity and access management

-   OIDC/OAuth 2.1. (v1.3: deferred for the pilot; VNTI token service
    per ADR-020. Machine clients authenticate with mTLS client
    certificates or `private_key_jwt` against a client registry.)
-   MFA for all users; stronger assurance for government officers.
    (v1.3: deferred, see FR-ID-002 deviation.)
-   RBAC for role capabilities and ABAC for country, case, purpose,
    classification, and resource scope.
-   Short-lived access tokens and refresh-token rotation.
-   Service-to-service mTLS.
-   Workload identity for Kubernetes services.
-   No shared officer accounts.
-   Privileged access management for production administration.
-   Periodic access recertification.

## 12.2 Data protection

-   TLS 1.2 minimum; TLS 1.3 preferred.
-   Encryption at rest for database, object storage, backups, and
    message storage.
-   Country-specific encryption keys where required.
-   Field-level encryption for highly sensitive identifiers.
-   HMAC-based matching tokens where needed and approved.
-   Data masking in logs, traces, support tools, and non-production.
-   No production personal data in development/test environments.
-   Secrets stored outside source control.
-   Key rotation and emergency revocation procedures.

## 12.3 Application security

-   OWASP ASVS-aligned verification.
-   OWASP API Security Top 10 controls.
-   CSRF protection for browser sessions.
-   Content Security Policy.
-   Secure upload validation and malware scanning.
-   File size/type limits and decompression-bomb protection.
-   SSRF protections for document and provider callbacks.
-   Rate limiting and bot protection.
-   Dependency and container scanning.
-   SAST, DAST, secret scanning, SBOM generation.
-   Signed builds and controlled deployment provenance.

## 12.4 Threat model

Threat scenarios MUST include: - Cross-country data leakage. -
Compromised officer account. - Insider browsing. - Forged identity
document. - Biometric presentation attack. - Fake or manipulated bank
statement. - Payment webhook forgery/replay. - Credential screenshot/QR
forgery. - Stolen traveller account. - Compromised external provider. -
Malicious workflow or policy publication. - Message replay or event
poisoning. - Search-index or cache tenant leakage. - Key compromise. -
Denial of service. - Data exfiltration through logs or exports. -
Incorrect identity merge. - False positive leading to unlawful adverse
action.

Each threat must have mitigation, detection, response, owner, and test
evidence.

------------------------------------------------------------------------

# 13. Non-functional requirements

## 13.1 Availability and resilience

**NFR-AVL-001:** Pilot target availability: 99.5% monthly for
traveller-facing core functions, excluding agreed maintenance and
external provider outages.

**NFR-AVL-002:** Production target should be configurable by deployment
and government SLA; 99.9% or higher may be required for critical
national deployments.

**NFR-AVL-003:** External provider failure must not corrupt application
state.

**NFR-AVL-004:** The system must support retries with backoff, circuit
breakers, timeout budgets, and dead-letter handling.

**NFR-AVL-005:** Recovery procedures must be tested, not only
documented.

## 13.2 Performance targets (initial engineering targets)

These are proposed design targets and must be validated through load
testing with realistic workloads.

-   Traveller profile read: p95 under 500 ms.
-   Application detail read: p95 under 700 ms.
-   Standard API write: p95 under 800 ms excluding external provider
    calls.
-   Credential online verification: p95 under 500 ms under normal load.
-   Officer queue query: p95 under 1 second for expected pilot volumes.
-   Workflow event processing: 95% within 5 seconds for internal events.
-   Payment callback processing: durable acknowledgement within 2
    seconds after validation.
-   Search must be country-scoped and must not expose raw protected
    identifiers.
-   OCR processing is asynchronous; provide status and progress rather
    than blocking the API request.

Do not promise a production passenger throughput or 1:N biometric
performance until the selected biometric provider, national environment,
and load profile are known.

## 13.3 Scalability

-   Horizontal scale for API and worker components.
-   Partition Kafka topics by aggregate/country where useful.
-   Database indexing and partitioning based on measured workloads.
-   Country-specific scaling and deployment options.
-   Avoid premature sharding.
-   Search and analytics workloads must not impair transactional
    processing.

## 13.4 Observability

-   Distributed traces across APIs, workflow, Kafka, and provider calls.
-   Structured logs with correlation IDs.
-   Metrics for latency, throughput, queue age, retries, failures, and
    country partition.
-   No raw PII, passport numbers, biometrics, or financial transactions
    in logs.
-   Alerting for security anomalies, integration outages, delayed
    workflows, payment reconciliation gaps, and credential status
    propagation.

## 13.5 Accessibility and localisation

-   Responsive web interfaces.
-   Arabic and English at pilot, with RTL support.
-   WCAG 2.2 AA target for traveller-facing interfaces.
-   Locale-aware date, number, and currency formatting.
-   Store timestamps in UTC and display in user/country time zone.
-   Do not use localised text as identifiers.

## 13.6 Maintainability

-   Automated unit, integration, contract, architecture, security, and
    end-to-end tests.
-   Code formatting and analyzers.
-   Versioned OpenAPI and event schemas.
-   Architecture decision records.
-   Migration scripts reviewed and tested.
-   No hidden runtime schema generation.
-   Keep modules cohesive and avoid circular dependencies.

------------------------------------------------------------------------

# 14. User interface requirements

## 14.1 Traveller portal

Primary navigation: - Overview - My Profile - Identity & Verification -
Apply to a Destination - My Applications - My Authorisations - Travel
History (only if enabled and legally visible) - Documents -
Notifications - Privacy & Consent - Support

(v1.2) The traveller channel is a native mobile application (Android
and iOS) plus the web portal. Chip reading, provider SDK capture and the
wallet are available only in the native application; the web portal
offers the remaining functions.

Overview should show: - Profile completion and identity assurance
status. - Active authorisations by destination. - Applications requiring
action. - Expiring documents and authorisations. - Recent application
activity. - Clear distinction between VNTI profile verification and
destination approval.

## 14.2 Country officer portal

Primary modules: - Work Queue - Applications - Screening - Evidence
Review - Financial Review - Movement/Compliance - Authorisations -
Appeals/Reconsideration - Reports

Officer case view should show: - Application summary and status. -
Applicant identity and linked travel document. - Evidence timeline and
provenance. - Assessment dimensions and source quality. - Outstanding
tasks. - Workflow execution history. - Policy version and rule
explanations. - Decision controls based on officer permissions. - Audit
trail.

## 14.3 Country administration portal

(v2.9) A section of the government portal (FR-ADM-011).

-   Country profile and branding.
-   Application products.
-   Eligibility rules.
-   Dynamic forms.
-   Fee schedules and payment integration.
-   Workflow definitions.
-   Policy/risk matrix.
-   KYC/biometric/screening adapters.
-   User/role management.
-   Notifications and languages.
-   Retention and disclosure policies.
-   Federation agreements and exchange permissions.
-   Reporting and operational health.

## 14.4 Platform operations portal

(v2.9) Not a separate portal: the items below that exist are the
*Citizen profiles* section of each country's government portal, visible
only to staff with home-service permissions (FR-ADM-011, ADR-052).

-   Deployment/instance health.
-   Country onboarding status.
-   Integration health without unrestricted national case access.
-   Signing key status.
-   Certificate/trust registry status.
-   Platform-level audit.
-   Support tickets and operational incidents.
-   Aggregated metrics only where approved.

------------------------------------------------------------------------

# 15. Country onboarding and configuration

A country is not activated merely by creating a tenant. It must complete
a controlled onboarding checklist.

1.  Signed participation agreement and legal basis.
2.  Data-sharing and federation agreement.
3.  Data controller/processor/operator roles documented.
4.  Data residency and deployment model approved.
5.  Country authority and decision roles identified.
6.  Application products and eligibility rules supplied.
7.  Required evidence and document templates supplied.
8.  Fees, currency, taxes, payment provider approved, and that fees are not refundable.
9.  Workflow and policy configuration approved.
10. KYC/biometric/security/financial sources approved.
11. Border/API/PNR integration scope approved.
12. Signing keys, certificates, and trust relationships established.
13. Officer accounts provisioned (MFA when the FR-ID-002 deviation is
    closed) and the country's written acceptance of the deviation.
14. Retention, correction, appeal, and disclosure policies configured.
15. Integration contract tests passed.
16. Security assessment and penetration test completed.
17. Operational runbooks and training completed.
18. Pilot acceptance signed by the country authority.

Each country configuration must be versioned and effective-dated.

------------------------------------------------------------------------

# 16. Test strategy and acceptance criteria

## 16.1 Required test layers

1.  Unit tests for domain and application services.
2.  NHibernate mapping and repository integration tests against
    PostgreSQL.
3.  API contract tests.
4.  Workflow engine definition and execution tests.
5.  Policy engine tests with known scenarios.
6.  Payment provider simulator and webhook replay tests.
7.  Federation signature, trust, consent, and purpose tests.
8.  Tenant isolation and cross-country penetration tests.
9.  File upload, OCR, malware, and document integrity tests.
10. Movement idempotency, out-of-order, correction, and reconciliation
    tests.
11. Credential signing, expiry, revocation, and offline verification
    tests.
12. End-to-end traveller and officer journeys.
13. Load and resilience tests.
14. Disaster recovery tests.
15. Accessibility and localisation tests.

## 16.2 Mandatory pilot acceptance scenarios

**AT-001 --- Reusable profile:** A traveller creates one VNTI profile
and adds a valid passport. The profile can be reused for a second
destination application without creating a second traveller identity.

**AT-002 --- Independent destination applications:** The traveller
applies to Saudi Arabia and pays the Saudi fee. A separate UAE
application can later be created with a separate UAE fee and workflow.

**AT-003 --- No payment leakage:** Saudi payment cannot satisfy UAE
payment. Each application has its own payment order, merchant/treasury
configuration, and reconciliation record.

**AT-004 --- Country isolation:** Saudi officer cannot view UAE
application or UAE national records. UAE officer cannot view Saudi
application or Saudi national records.

**AT-005 --- Controlled evidence reuse:** UAE can reuse a valid identity
attestation if UAE policy accepts it and the purpose/legal basis
permits. UAE cannot access raw source data merely because it exists in
VNTI.

**AT-006 --- Country-specific policy:** Saudi and UAE can require
different documents, checks, fees, and validity periods without a
software deployment.

**AT-007 --- Human resolution:** A possible security match routes to an
authorised officer and cannot automatically deny the traveller.

**AT-008 --- Evidence confidence:** OCR extraction confidence is
displayed separately from authenticity assessment.

**AT-009 --- Workflow versioning:** An application started under
workflow version 1 remains on version 1 after version 2 is published,
unless explicitly migrated.

**AT-010 --- Credential revocation:** A revoked destination
authorisation is reflected by the online verification endpoint and by
the approved offline status mechanism within its defined freshness
window.

**AT-011 --- Movement distinction:** A PNR booking is not recorded as
actual entry or exit.

**AT-012 --- No inferred overstay:** Missing exit data creates a
discrepancy or inconclusive state, not an established overstay.

**AT-013 --- Compliance coverage:** A Travel Compliance Attestation
lists the countries and time period covered and does not claim global
coverage.

**AT-014 --- Auditability:** An auditor can reconstruct who accessed or
changed a case, why, and under which policy/workflow version.

**AT-015 --- Country boundary negative tests:** Attempts to bypass
country scope through direct API calls, query parameters, cache keys,
search, export, or message subscriptions are denied and logged.

**AT-016 --- Multi-destination independence (v1.3):** One submission to
two destinations yields two applications, two fee quotes and two
decisions; refusing one does not change the other's state.

**AT-017 --- Duplicate profile (v1.5):** A second account with the same
passport cannot add it; a profile whose name, date of birth and
nationality exactly match an active profile of the same home service is
held for its reviewer; no merge or refusal happens automatically; no
face template is stored (v1.6).

**AT-018 --- Passport re-link (v1.3):** When the bound passport expires
or is replaced, the authorisation moves to "requires re-link" and the
node receives a document change notice, not a silent update.

**AT-019 --- Subject identifiers (v1.3):** Two destinations receive
different subject identifiers for the same traveller.

**AT-020 --- Verifier claim set (v1.3):** A registered verifier receives
only its registered claim set; an unregistered verifier receives
nothing.

**AT-021 --- Quote immutability (v1.3):** An accepted quote and its fee
lines are unchanged after the destination changes its fee schedule.

**AT-022 --- Home-country attestation (v1.4):** A destination that
requires an attestation refuses a submission without one; after the home
country issues one, the destination's `homeAttestation` activity passes,
and the combined card shows it without the full passport number.

**AT-023 --- Lanes-only country (v1.4):** A submission to a lanes-only
country is refused by the home service.

**AT-024 --- Fast track (v1.4):** A grant under a product with fast-track
entitlement carries it in the credential and on the combined card.

**AT-025 --- Employer change (v1.4):** Changing the employer informs the
destination holding it, which opens an officer review task; completing
the review needs a note.

**AT-026 --- Lost device (v1.4):** A wallet reset retires the old status
list entry and a fresh wallet offer reaches the traveller.

**AT-027 --- Reminder and renewal (v1.4):** An authorisation inside the
reminder window produces exactly one reminder; one-step renewal creates
one linked application, and a second renewal while it is open is
refused.

**AT-028 --- Home-country KYC (v1.5, v1.6):** A national of a
participating country is verified by that country's home service with
its own provider; the evidence a destination receives names that
country and the basis "home". The same national is refused by another
member's home service.

**AT-029 --- Visited-country KYC (v1.5, v1.6):** A non-member national
who declares the member country visited last is verified by that
country's home service, and the evidence records the basis "visited";
one who does not declare it is refused.

**AT-030 --- Destination identity check (v1.5):** A workflow with an
`identityVerification` step waits for the traveller's capture, records
the destination provider's result, and takes the timeout path when no
capture arrives in time.

**AT-031 --- Node to node (v1.6):** An application from one member's
home service to another member's node gets its status, decision and
credential back at that home service only; a message about the
application from any other home service is rejected; the destination's
node never contacts a central service.

**AT-032 --- National ID card (v1.8):** A traveller holding a passport
and a national ID card applies with the ID card to a product that
accepts it; the authorisation and credential carry document type ID; a
product that accepts only passports refuses the ID card.

**AT-033 --- National ETA link (v1.8):** A grant under a linked product
answers pending at the border while the national system is down, then
authorised with the national reference once registration succeeds; a
forged national callback is rejected and a signed revocation revokes
the authorisation.

**AT-034 --- Legal basis gate (v1.8):** With the exchange instrument for
one member removed, publication is refused and that member's travellers'
applications are not accepted.

**AT-035 --- Lane enrolment (v1.8):** A lanes-only country grants a lane
enrolment whose credential carries no visa effect, and verification
answers lane enrolment, not authorised.

**AT-036 --- Lane recognition (v1.8):** A lane credential issued by a
recognised member is accepted at another member's border for lanes
only; after the issuer suspends it, it is not lane eligible.

**AT-037 --- First-time visitor (v1.9):** A non-member national who never
visited a member registers as a first-time visitor and applies; the
destination's workflow branches on `firstVisit` to its identity step,
waits for the provider's signed result, and an officer grants; border
verification answers authorised without fast-track lanes and flags the
first arrival; after the recorded entry the flag is cleared and the
traveller's basis becomes `visited`. A forged provider result is
rejected.

**AT-038 --- First-time visitors not accepted (v1.9):** A destination that
does not accept first-time visitors refuses their application at
intake with a reason the traveller sees.

**AT-039 --- Card issued from the workflow (v2.0):** After an officer
grants, the destination's card step records "requested"; the home
service issues card `VNTI-<home>-...` version 1 and sends one print
order with the granted destination and no photo; a second print while
the order is open is refused; after the bureau reports delivered, a
reprint makes version 2 of the same number.

**AT-040 --- No card without a grant (v2.0):** After a refusal the card
step records "skipped" and the traveller has no card.

**AT-041 --- Integration client allowlist (v2.1):** A client created by
one administrator cannot get a token until another approves it; a token
request from an address outside its networks is refused and audited; a
call outside its scopes is refused; after suspension its existing token
is refused. (v2.5) A request without a TOTP code, with a wrong one or
with one already used gets no token.

**AT-042 --- Country settings dual control (v2.1):** A settings version
activated by its own author is refused; activated by a second person it
becomes the only active version and its branding is served publicly.

**AT-043 --- Permission exceptions (v2.1):** A granted permission
appears in the account's effective permissions; an administrator cannot
change their own exceptions.

**AT-044 --- Allowed outcomes (v2.1):** With a human task that allows
only refuse and request information, the case detail lists those
outcomes and a grant is refused with a conflict.

**AT-045 --- Dry run and change note (v2.1):** A dry run returns the
route and stores no run; submitting a version without a change note is
refused.

**AT-046 --- Service content in the catalogue (v2.2):** A version with
an Arabic summary and a document requirement, once approved, appears in
every home catalogue with that content, the requirement and the entry
limit.

**AT-047 --- Fee breakdown (v2.2):** The breakdown of a version shows
each line, the tax included, the platform line in the product's
currency and totals that match the quote the destination issues.

**AT-048 --- Required document (v2.2):** A submission without a
required document is refused naming the document; a file of a type the
requirement does not accept is refused; after upload the officer sees
the document with its hash and downloads identical bytes, and the
stored package holds no file content.

**AT-049 --- Entry limit (v2.2):** With a limit of one entry, the
second verification after a recorded entry answers `entries-used` and
a second entry opens an `EntryLimitExceeded` discrepancy.

**AT-050 --- Content languages and rich text (v2.3):** A product with
English and French content publishes; a link to a `javascript:` address,
an unknown element or attribute, or a heading level 1 is refused at the
node and again by the home mirror; the traveller portal shows French
content to a French reader and the default language otherwise.

**AT-051 --- Declared trip (v2.3):** A trip cannot be declared before the
grant. After the grant, two trips by air and by sea are both answered
clear, the second after the first; the destination's trip list never
contains the booking reference.

**AT-052 --- Trip path rules (v2.3):** A trip path that reaches payment,
card issuance, the destination identity check, automatic grant or the
officer task is refused, as is a trip entry that names the first step
or no step.

**AT-053 --- Consult issuer (v2.3):** On each trip the case shows a
consultIssuer result from the traveller's home service; without a trip
reconfirmation instrument for that country the result is unavailable and
the trip needs action.

**AT-054 --- Choice answers (v2.4):** An application whose choice answer
is not one of the lookup's codes is refused by the home service with the
question named, and by the node at intake; a listed code is accepted.

**AT-055 --- Template languages (v2.4):** A destination saves a template
in Haitian Creole; a traveller whose language is Haitian Creole receives
it, and one whose language has no template receives English.

**AT-056 --- Country pack (v2.4):** With the country pack enabled, a demo
node publishes the pack's products under dual control with their lookups
and templates, and skips a product whose workflow names a connection the
node does not have.

**AT-057 --- Access between countries (v2.5):** Jamaica grants Trinidad
and Tobago access. A correctly signed message from Trinidad and Tobago
is refused without a grant token, from an address that is not listed,
for a permission that was not granted, while a change waits for
approval, and after suspension, at Jamaica's node and at its traveller
service. Each refusal is in Jamaica's audit trail with the address and
the reason. Neither the secret nor the TOTP key can be read back in
either country.

**AT-058 --- Home approval first (v2.6):** A Jamaican citizen applies to
Trinidad and Tobago. Jamaica's home approval decides first while the
application for Trinidad and Tobago waits; after Jamaica grants,
Trinidad and Tobago receives it. When Jamaica refuses, Trinidad and
Tobago never receives it.

**AT-059 --- Single payment (v2.6):** With Jamaica on single payment, the
traveller pays once, to Jamaica, in JMD, including Trinidad and Tobago's
fee at Jamaica's rate. Trinidad and Tobago opens no checkout. After a
refusal by Jamaica nothing is refunded (amended v3.31).

**AT-060 --- Risk level and nationality workflow (v2.6):** Trinidad and
Tobago runs its variant for Jamaican citizens; the case shows the
variant's steps and a risk level with the criteria that matched. The
level is not in any message to Jamaica or the traveller.

**AT-061 --- Card after every decision (v2.6):** No card is issued while
any country of the submission has not decided. When the last one
decides, the card is issued with the granted countries only.

**AT-062 --- Attribute rules and risk ceiling (v3.1):** In Jamaica, an
officer given the supervisor role as an extra role gets its permissions
at the next sign-in. With an office network set, the same token works
from the office and is refused (403, audited) from elsewhere. With an
access period that has ended, sign-in fails. With a medium risk ceiling,
the officer cannot grant a case the matrix rates critical, and a
supervisor without a ceiling can. An outside system holding the officer
role gets `applications.read`; once its access period ends, its earlier
token is refused.

**AT-063 --- Form per nationality and no payment (v3.2):** In Jamaica, a
form SYR-DETAILS is built and named for Syrian applicants in a service
set to take no payment. A Syrian traveller adding Jamaica sees the form;
submitting without a required answer, without the confirmation or with a
bad date is refused (400); a complete submission goes to Jamaica with no
checkout and no fee, and the officer sees the labelled answers. A
Jordanian traveller sees no form. Editing the form after publication does
not change what the published version asks.

**AT-064 --- Technical Admin (v3.3):** In Trinidad and Tobago, an account
created with the Technical administrator role opens the case list,
services, forms, workflows, users, roles, settings, integration clients,
integrations, home attestations, cross-border requests, audit and
reports, and with the same sign-in the citizen profile queues and trust
store of the TT home service; it opens nothing of Jamaica, and the role
is not offered for an outside system.

**AT-065 --- Resident of a member country (v3.4):** A Syrian traveller
signs up with Trinidad and Tobago and declares a TT residence permit.
An unknown, mismatched or expired permit is refused with the register's
reason; a valid one makes the traveller a resident, verified, with the
permit number masked in the profile. TT decides first; the officer sees
"verified" and the residence; the authorisation ends on the permit's
last day, not after the service's 365 days.

**AT-066 --- Partially verified (v3.4):** A first-time visitor's
authorisation is partially verified and the border check says so; the
first recorded entry clears it and the home service records "confirmed
in person by JM". When TT's settings stop taking partially verified
travellers, a first-time visitor hosted by TT sees TT listed before
payment and the submission is refused with nothing charged.

## 16.3 Definition of done

A feature is not complete unless: - Requirements and acceptance criteria
are met. - Tests cover positive, negative, and permission scenarios. -
API/event contracts are documented. - Audit events are implemented. -
Error and retry behaviour is defined. - Country isolation is tested
where relevant. - Telemetry is present without leaking PII. - Database
migrations are included. - Security review is complete for sensitive
flows. - User-facing and officer-facing behaviour is documented.

------------------------------------------------------------------------

# 17. Implementation roadmap for Claude Code

The project must be implemented incrementally. Claude Code must not
attempt to generate the entire platform in one pass.

## Milestone 0 --- AMAN assessment, repository strategy, and architecture baseline

This milestone is a mandatory discovery and design gate. It must happen before generating a new VNTI solution or implementing replacement versions of capabilities that may already exist in AMAN.

Deliver:
- Read-only assessment of the AMAN repository and its build/test process.
- AMAN capability matrix covering authentication/login, authorisation, dynamic workflow, risk matrix, policy studio, UI design system, audit, integration patterns, shared .NET foundation, and deployment/CI.
- Reuse/adapt/reimplement/reference-only recommendations with source evidence and ADRs.
- A VNTI repository and Claude Code Cloud development-environment plan, isolated from AMAN production and development environments.
- Approved VNTI module boundaries and dependency rules.
- Buildable VNTI baseline only after the reuse decisions are approved.
- PostgreSQL/NHibernate baseline, API conventions, observability, local development environment, CI pipeline, and environment configuration.
- Authentication baseline that reuses or adapts AMAN only if the assessment approves it; otherwise document the replacement rationale.
- Workflow and risk-matrix integration plan that explicitly reuses/adapts AMAN candidates before creating new engines.

Acceptance:
- AMAN remains unchanged.
- The VNTI repository can build and test independently.
- No VNTI runtime dependency on AMAN databases or undocumented AMAN endpoints exists.
- Reuse decisions are documented and approved.
- Country isolation, identity boundaries, and dependency rules have automated tests or an approved test plan.
- No EF Core, CQRS, mediator, or unapproved architecture packages are introduced.

## Milestone 1 --- Identity and traveller profile

Deliver: - Traveller account and profile. - Document metadata and secure
upload. - Identity verification mock adapter. - Consent records. -
Profile status. - Traveller portal profile pages. - Audit.

Acceptance: - Traveller can register, verify account, create profile,
add document, and see verification state. - Sensitive values are
protected. - No country can browse another country's profile.

## Milestone 2 --- Destination catalogue and application lifecycle

Deliver: - Country/product catalogue. - Country application
configuration. - Dynamic form schema. - Draft/submission lifecycle. -
Evidence requirement evaluation. - Application timeline. - Officer queue
and case detail. - Integrate the approved AMAN workflow capability or implement only the documented VNTI-specific gaps; do not create a second workflow engine by default.

Acceptance: - Country A and Country B can publish different application
products and requirements. - One traveller can create separate
applications to both. - Application state and snapshots are persisted.

## Milestone 3 --- Fees and payments

Deliver: - Fee schedules. - Payment order. - Payment simulator. -
Webhook processing. - Reconciliation foundation. -
Country-specific finance configuration.

Acceptance: - Separate application fees are charged per destination. -
Duplicate callbacks do not duplicate payment. - A client cannot alter
the amount or destination merchant.

## Milestone 4 --- Policy studio and officer assessment

Deliver: - VNTI country policy definitions and versioning. - Assessment findings. - Explainable rule outcomes. - Manual tasks and escalations. - Decision and reconsideration workflows. - Integrate the approved AMAN risk-matrix capability or adapt it to VNTI dimensions and destination-specific policy outcomes; do not build a parallel risk matrix without an approved ADR.

Acceptance: - Country policies can be changed without deployment. -
Possible matches route to human review. - Decision provenance is
complete.

## Milestone 5 --- Credential and federation

Deliver: - Digital credential schema. - Signing and verification. -
Status/revocation. - Federation agreements. - Signed request/response
protocol. - Two-country federation simulator.

Acceptance: - A destination can request one purpose-bound attestation. -
Source country can approve/deny. - No unrestricted cross-country search
exists. - Credential signature and status are verifiable.

## Milestone 6 --- KYC, biometrics, security and financial evidence

Deliver: - Provider-neutral adapters. - Mock KYC and biometric
providers. - Security screening adapter contract. - Financial document
OCR pipeline. - Financial evidence review. - Provider outage and retry
handling.

Acceptance: - Provider-specific logic remains outside core domain. - OCR
confidence and authenticity are separate. - Country-specific policies
select providers and checks.

## Milestone 7 --- API/PNR and movement compliance

Deliver: - API and PNR schemas. - Airline event schemas. - National
border movement adapter. - Event reconciliation. - Stay calculation
engine. - Compliance findings and attestations.

Acceptance: - Expected movement is distinct from actual movement. -
Duplicate and out-of-order events are handled. - Missing exit does not
create automatic overstay. - Attestation states coverage and
limitations.

## Milestone 8 --- Pilot hardening and country onboarding

Deliver: - Security threat model. - Penetration test remediation. - Load
and resilience tests. - Backup/restore and disaster recovery. - Country
onboarding runbook. - Operational dashboards. - Officer training
material. - Production deployment manifests. - Pilot acceptance report.

Acceptance: - Country authority signs off the workflow, policies,
integrations, data governance, and border verification process. - No
unresolved critical/high security issues. - Operational support and
incident response are tested.

## Indicative schedule

A realistic pilot may require approximately 9--15 months depending on
team size, national agreements, provider procurement, integration
access, and security approval. Software development is not the only
critical path; legal and government integration agreements may dominate.

  Workstream                                Indicative duration
  --------------------------------------- ---------------------
  Foundation and architecture                        4--6 weeks
  Profile and identity                               6--8 weeks
  Destination applications and workflow             8--12 weeks
  Payment and policy                                 6--8 weeks
  Credential and federation                         8--10 weeks
  Verification integrations                         8--12 weeks
  Movement/compliance                               8--12 weeks
  Pilot hardening                                   6--10 weeks

Some workstreams can overlap after interfaces and contracts stabilise.
Do not use these durations as a contractual estimate without sizing the
team and integration scope.

------------------------------------------------------------------------

# 18. Claude Code execution instructions

The following instructions are part of the implementation handoff.

## 18.1 Operating rules

1. Read this SRS completely before changing the repository.
2. Inspect the VNTI repository and the separately provided AMAN reference repository. Treat AMAN as read-only unless the user explicitly authorises changes.
3. Complete the AMAN capability assessment before creating replacement authentication, workflow, or risk-matrix implementations.
4. Do not overwrite or restructure existing code without first explaining the impact.
5. Create `docs/` and record this SRS as the baseline.
6. Produce an implementation plan and ADRs before major coding.
7. Implement one milestone at a time.
8. Keep the solution buildable and tests green after each milestone.
9. Do not invent government integration endpoints, provider credentials, or legal permissions.
10. Use simulators and clearly labelled mock adapters until real contracts and credentials are supplied.
11. Never use real personal data in seed data or tests.
12. Do not use EF Core, CQRS, mediator patterns, or arbitrary microservice decomposition.
13. (amended v1.2) Use NHibernate with convention automapping applied only to an explicit list of registered entity types, never to whole assemblies; no runtime SchemaUpdate or SchemaExport; schema changes as versioned SQL migrations; a CI test checks that the generated mappings match the migrated schema (ADR-010).
14. Keep domain models simple; put business rules in services.
15. Enforce country isolation in every access path.
16. Add automated negative tests for cross-country access.
17. Keep country policies and workflows configurable and versioned.
18. Do not implement a global risk score or "non-threat" status.
19. Do not automatically reject possible matches or incomplete evidence.
20. Do not infer an overstay from missing movement data.
21. Do not embed raw bank statements or biometric templates in events or credentials.
22. Ask for clarification only when an unresolved decision blocks safe implementation; otherwise use the documented provisional assumption and record it.
23. Keep `docs/implementation-status.md` updated with completed work, outstanding work, risks, and next milestone.
24. Do not copy the AMAN repository wholesale, share databases, reuse production secrets, or create an undocumented runtime dependency on AMAN.
25. All code reuse must identify its source, version, owner, licence, dependencies, tests, and VNTI-specific changes.

## 18.2 Required first response from Claude Code

Before coding, Claude Code must return:
- AMAN repository access/build assessment and technology inventory.
- Capability matrix for authentication/login, authorisation, workflow engine, risk matrix, UI system, audit, integrations, and deployment.
- Exact reuse/adapt/reimplement/reference-only recommendation for each capability.
- Gaps between AMAN capabilities and VNTI requirements.
- Proposed repository and Claude Code Cloud environment boundaries.
- Proposed VNTI module boundaries.
- Proposed database strategy and country isolation model.
- Proposed authentication/authorisation approach.
- Initial ADR list.
- Milestone 0 implementation plan.
- Risks, unresolved decisions, and assumptions.

It must not start implementing the entire product immediately.

## 18.3 Claude Code Cloud development environment

The user intends to develop VNTI in a dedicated Claude Code Cloud environment while AMAN remains available in the user's workspace as the reference product. The environment must be designed to make AMAN inspectable without allowing accidental changes to AMAN or access to production data.

### Recommended repository arrangement

- **VNTI repository:** separate repository; Claude Code has read/write access to the VNTI working branch and pull-request workflow.
- **AMAN repository:** separately mounted/connected as a read-only reference wherever the cloud development product supports this. Claude Code may inspect source, tests, project files, and documentation, but must not commit, push, or modify AMAN.
- **Shared packages:** only approved, versioned packages may be consumed by VNTI. If an AMAN capability must be extracted, perform that as a separately reviewed change in the appropriate repository and publish a versioned package.
- **Environment:** isolated VNTI cloud development environment with its own database, object storage, message broker, cache, identity configuration, test accounts, and deployment namespace.

If the cloud workspace cannot securely mount two repositories, provide Claude Code with a controlled AMAN reference checkout or a curated, sanitised architecture/code snapshot. Do not solve this by copying the whole AMAN source into the VNTI repository. The exact cloud workspace mechanism must be confirmed against the selected Claude Code product configuration; do not assume a feature or permission exists.

### Environment separation and security

1. Never provide production credentials, signing keys, HSM material, real traveller data, bank statements, biometric templates, or government integration secrets to the cloud development environment.
2. Use synthetic data and mock integrations. Any sanitised sample must be reviewed to ensure re-identification is not possible.
3. Use separate development credentials and least-privilege repository permissions. AMAN reference access must be read-only.
4. Keep `.env` files, tokens, certificates, private keys, and secrets out of Git and prompt transcripts. Use the cloud platform's approved secret manager and rotate credentials if exposure is suspected.
5. Do not connect the VNTI development environment to AMAN production databases, production message brokers, or live government endpoints.
6. Use isolated database schemas/instances and separate object-storage buckets. Do not share AMAN databases or reuse AMAN production records.
7. Require code review before merging; run unit, integration, architecture, dependency, secret-scanning, and security tests in CI.
8. Use branch protection and prevent direct commits to protected branches.
9. Record environment setup, dependency versions, and reproducible startup steps in `docs/development/cloud-environment.md`.
10. The VNTI cloud environment is for development and testing only until security, residency, and government data-processing approvals explicitly permit a production deployment model.

### Cloud environment acceptance criteria

- Claude Code can inspect approved AMAN source and documentation without write permission.
- Claude Code can modify and test only the VNTI repository.
- VNTI builds and tests without requiring an AMAN production service or database.
- All external services are local containers, development instances, or mocks.
- No secrets or personal data are present in repository history, test fixtures, logs, or prompts.
- A clean environment can be recreated from documented steps.

## 18.4 Required ADRs

At minimum: - ADR-000 AMAN reuse, extraction, and reference boundary. - ADR-001 Modular monolith for initial release. - ADR-002
Federated national data sovereignty. - ADR-003 Country-scoped
authorisation and data access. - ADR-004 Traveller identity and
pseudonymous VNTI ID. - ADR-005 Evidence provenance and immutable
history. - ADR-006 Destination-on-demand applications and independent
payments. - ADR-007 Workflow definition and execution model. - ADR-008
Policy versioning and explainable assessment. - ADR-009 Digital
credential format and trust model. - ADR-010 NHibernate mapping
conventions. - ADR-011 Kafka event envelope and idempotency. - ADR-012
API/PNR versus actual border movement model. - ADR-013 Financial
document processing and data minimisation. - ADR-014 Audit, retention,
and data-subject rights. - ADR-015 Deployment options: dedicated
national instance versus isolated shared tenant. - ADR-016 VNTI/AMAN repository and runtime separation. - ADR-017 Claude Code Cloud development environment and repository permissions. - ADR-018 Workflow engine reuse/adaptation decision. - ADR-019 Risk matrix reuse/adaptation decision. - ADR-020 Authentication and authorisation reuse/adaptation decision. - ADR-021 Multi-destination submission (v1.2). - ADR-022 Hub face deduplication gallery (v1.2).

## 18.5 First prompt to Claude Code

``` text
You are the lead software architect and implementation engineer for VNTI.

Read the complete VNTI-SRS-001 document before making changes. You have access to two distinct codebases: (1) the VNTI repository, which is the only repository you may modify, and (2) the AMAN repository, which is a read-only reference unless the user explicitly authorises otherwise.

IMPORTANT: AMAN already contains capabilities including authentication/login, dynamic workflows, and a risk matrix. Do not create replacements before inspecting these capabilities. Your first milestone is discovery and architecture, not feature implementation.

First, inspect AMAN and produce a capability assessment for:
- Authentication, login, identity lifecycle, and MFA.
- Authorisation, roles, permissions, and resource/country scoping.
- Dynamic workflow definitions and execution runtime.
- Risk matrix, assessment dimensions, explainability, and human review.
- Policy Studio/configuration, if present.
- UI design system, components, tokens, localisation, and accessibility.
- Audit, integration adapters, shared .NET foundation, NHibernate conventions, CI/CD, and deployment.

For each capability, recommend reuse as-is, adapt/extract, reimplement, or reference-only. Identify exact source projects and dependencies, test coverage, security gaps, AMAN-specific assumptions, VNTI gaps, and the reason for your recommendation. Do not copy the whole AMAN repository. Do not modify AMAN. Do not connect to AMAN production databases or services.

Then propose the VNTI architecture and an isolated Claude Code Cloud development environment. VNTI must have its own repository, database, configuration, secrets, deployment pipeline, and test data. Give read-only access to AMAN and write access only to VNTI. If the cloud environment cannot mount both repositories safely, propose a curated read-only reference snapshot rather than copying AMAN wholesale. Use synthetic data and mocks only.

Technical constraints:
- .NET 10 and C# 14.
- Clean Architecture / Service Architecture.
- PostgreSQL and NHibernate, using explicit reviewable mapping conventions.
- SvelteKit, TypeScript, and Tailwind CSS 4 for the web client, subject to the AMAN UI assessment.
- Kafka for asynchronous integration events.
- Redis only where justified.
- Kubernetes and Helm for deployment.
- No EF Core.
- No CQRS or mediator.
- No speculative microservices.
- Domain models should remain simple; business rules belong in services.
- All country-owned resources must be isolated and authorised server-side.
- Do not invent external government APIs, provider credentials, legal authority, or data-sharing permissions.
- Do not create a new workflow engine or risk matrix unless the assessment proves reuse/adaptation is unsuitable and an ADR explains why.

Deliver the assessment documents listed in Section 9.1.1, the cloud environment plan in Section 18.3, the initial ADRs, and a Milestone 0 task breakdown with acceptance tests. Report all assumptions and blockers. Do not start feature implementation until the user approves the assessment and architecture.
```

## 18.6 Subsequent milestone prompt template

``` text
Continue VNTI implementation using VNTI-SRS-001 and the approved ADRs.

Implement Milestone [N] only.

Before coding:
1. Review implementation-status.md.
2. Review the relevant requirements and ADRs.
3. Identify dependencies and any unresolved decisions.
4. Propose a concise task breakdown.

During implementation:
- Preserve existing approved architecture.
- Add tests for business rules, country isolation, state transitions, and failure paths.
- Use mock adapters where real integrations are not authorised or available.
- Add database migrations and API/event documentation.
- Do not implement unrelated future features.

At completion:
1. Run the full relevant test suite.
2. Report changed files and migrations.
3. Report test results.
4. Update implementation-status.md.
5. Record risks and incomplete items.
6. State whether the milestone acceptance criteria are satisfied.
Do not silently mark incomplete work as done.
```

------------------------------------------------------------------------

# 19. Provisional decisions and unresolved governance questions

These questions do not prevent Claude Code from building the technical
foundation, but they must be resolved before production deployment.

  ----------------------------------------------------------------------------
  Decision                Provisional recommendation   Must be approved by
  ----------------------- ---------------------------- -----------------------
  Operator model          Public-private partnership   Participating
                          or government-authorised     governments
                          operator                     

  Initial traveller scope Selected categories for      Pilot country
                          pilot; design for expansion  authorities

  Data architecture       Federated/hybrid; national   Each country
                          raw records retained locally 

  Financial verification  Optional by destination,     Destination authority
                          with risk-triggered checks   and legal counsel

  KYC                     External and national KYC    Country authority and
                          adapters                     procurement

  Pilot geography         Bilateral pilot first;       Participating
                          Jordan/UAE/Saudi can be a    governments
                          target if agreements are     
                          secured                      

  Traveller profile fee   Prefer free profile          Commercial/government
                          creation; charge destination model
                          application and optional     
                          paid services only if        
                          approved                     

  VNTI platform fee       Separate from national       Operator and country
                          government application fee   agreements

  Credential legal effect Pre-clearance/facilitation   Destination
                          only as defined by each      legislation/authority
                          destination                  

  Data retention          Per country and data         Data controller/legal
                          category                     authority

  Biometric storage       Source-system storage and    National biometric
                          signed evidence; no central  authority (v1.5,
                          store or gallery             v1.6)
                          (FR-ID-012, ADR-030/031)     

  Cross-border movement   Summary attestations by      Participating countries
  sharing                 default                      
  ----------------------------------------------------------------------------

**Additional governance questions (v1.2):**

| Decision | Provisional position | Must be approved by |
|---|---|---|
| Legal effect of a VNTI authorisation as a visa | Per destination law; VNTI records the effect the destination declares | Each destination |
| Hub face deduplication gallery | Dropped (v1.5, ADR-030): no gallery, home or visited country vets | Not needed |
| Central Hub and traveller vault (v1.6) | Dropped (ADR-031): each member's home service holds its own travellers; a member directory signed by each country lists keys and addresses only | Member countries |
| Who signs and publishes the member directory (v1.6, settled v1.7) | Each country signs its own entries; every member publishes and verifies member lists, no single owner (ADR-032) | Member countries |
| Home service holding non-member nationals' data (v1.6) | The visited member country holds it under its law (assumption A60) | Each member country |
| CSCA and PKD trust material | Supplied by participating governments, plus ICAO material where available | Each government's document authority |
| Carrier access to the boarding check | Registered carriers only, OK or NOT OK per destination | Each destination |
| Automated grant | Optional per destination, never automated refusal | Destination legal authority |
| Credential specifications | SD-JWT VC and Token Status List were in the IETF RFC Editor queue at the time of writing (docs/research) | Confirm status at the ADR-009 decision |

------------------------------------------------------------------------

# 20. Key risks and mitigations

  -----------------------------------------------------------------------
  Risk                    Why it matters          Required mitigation
  ----------------------- ----------------------- -----------------------
  No legal basis for      Technical capability    Agreements, purpose
  exchange                does not authorise      limitation,
                          government data sharing source-country approval

  Country sovereignty     Centralised raw data    Dedicated deployments
  objection               may block adoption      and federated exchange

  False identity linkage  Could contaminate       Confidence thresholds,
                          multiple countries'     human review,
                          decisions               reversible identity
                                                  links

  False positive          Can unfairly block a    Match resolution,
  watchlist match         traveller               source provenance,
                                                  appeal/correction

  Financial data          Bank/credit data is     Optional checks,
  overreach               highly sensitive and    minimisation,
                          context-specific        consent/legal basis,
                                                  separate
                                                  capacity/reliability

  OCR manipulation        Extracted values may be Authenticity
                          fabricated              assessment, direct bank
                                                  evidence, manual review

  Incomplete movement     Could create false      Coverage disclosure,
  feeds                   overstay claims         reconciliation, no
                                                  inference from missing
                                                  exit

  Provider outage         Blocks applications or  Retry, timeout, pending
                          leaves checks           states, alternative
                          incomplete              providers

  Credential compromise   Could enable            Signing keys/HSM,
                          unauthorised travel     revocation, status
                          claims                  checks, anti-replay

  Payment reconciliation  Financial and           Idempotent ledger,
  gap                     government audit        provider
                          exposure                reconciliation,
                                                  separate treasury
                                                  accounts

  Workflow                Could apply wrong       Versioning, simulation,
  misconfiguration        country rules           approval, effective
                                                  dates

  Cross-country leakage   Severe trust and legal  Isolation at every
                          impact                  layer, penetration
                                                  testing, negative tests

  Overambitious scope     Long delivery time and  Modular monolith,
                          unmanageable            staged roadmap, pilot
                          integration risk        scope control
  -----------------------------------------------------------------------

------------------------------------------------------------------------

# 21. Final product principles

- Reuse proven AMAN capabilities where the code, security model, and boundaries support VNTI; do not rebuild them by default.
- Keep VNTI independently deployable and operationally isolated from AMAN.
- Treat AMAN as read-only reference material during VNTI cloud development unless a separately approved change is authorised.

1.  **No universal clearance:** VNTI verifies evidence and issues
    destination-scoped authorisations; it does not certify a person as
    universally safe.
2.  **Sovereign decisions:** Each destination controls its rules, fees,
    workflow, decision, validity, suspension, and revocation.
3.  **Separate destination transactions:** One destination application
    and payment do not create or pay for another.
4.  **Reusable profile, not reusable approval:** Identity evidence can
    be reused where permitted; destination approval cannot be assumed to
    transfer.
5.  **Federated data sovereignty:** Countries retain control of their
    national records and approve purpose-bound disclosures.
6.  **Evidence before inference:** Store source, quality, confidence,
    validity, and provenance. Distinguish missing data from negative
    facts.
7.  **Human review for ambiguity:** Possible matches, uncertain identity
    links, and suspicious documents require appropriate review.
8.  **Explainable assessment:** Every outcome must trace to a policy
    version, evidence, and authorised decision.
9.  **Privacy by design:** Share the minimum necessary assertion, not
    raw records by default.
10. **Incremental delivery:** Build a working, tested core before
    integrating every external source.

------------------------------------------------------------------------

# 22. Research references

The following official materials were used to establish the ABTC
reference model and its operational lessons. These are research
references, not legal advice or a substitute for bilateral/multilateral
agreements.

1.  APEC, **APEC Business Travel Card (ABTC and virtual ABTC)**,
    programme description and application process (page updated May
    2026):\
    https://www.apec.org/what-we-do/committee-on-trade-and-investment/business-mobility-group/apec-business-travel-card-abtc-and-virtual-abtc

2.  APEC, **Frequently Asked Questions for APEC Business Travel Card
    Clients**:\
    https://www.apec.org/groups/committee-on-trade-and-investment/business-mobility-group/faq

3.  APEC Business Mobility Group, **Performance Review Study of the APEC
    Business Travel Card (ABTC) Scheme --- Final Report**, May 2025:\
    https://www.apec.org/publications/2025/05/performance-review-study-of-the-apec-business-travel-card-%28abtc%29-scheme---final-report

4.  Australian Department of Home Affairs, **Apply for an ABTC**:\
    https://immi.homeaffairs.gov.au/entering-and-leaving-australia/business-travel-card/applying-for-an-abtc

5.  Australian Department of Home Affairs, **ABTC costs**:\
    https://immi.homeaffairs.gov.au/visas/getting-a-visa/fees-and-charges/fees-and-charges-for-other-services/apec-business-travel-card-costs

6.  Australian Department of Home Affairs, **ABTC Charging Arrangement
    2024**:\
    https://immi.homeaffairs.gov.au/entering-leaving-subsite/files/abtc-charging-arrangement.pdf

7.  Singapore Immigration & Checkpoints Authority, **APEC Business
    Travel Card for Singapore Citizens**:\
    https://www.ica.gov.sg/information-and-e-services/entry-and-departure/departing-singapore/apec-business-travel-card-for-singapore-citizens

8.  APEC ABTC System, **Application Status Check**:\
    https://abtc-aps.org/abtc-core/status/check.html

------------------------------------------------------------------------

**End of VNTI-SRS-001**
