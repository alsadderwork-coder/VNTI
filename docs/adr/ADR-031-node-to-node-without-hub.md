# ADR-031: Node-to-node operation without the Hub

Status: Accepted for implementation (15 December 2026). Direction and the home-country model decided by Ahmad; the shared directory, its signing and the app talking to the home node are recommendations taken as overturnable assumptions. Decision 4 (one shared directory) amended by ADR-032: each member publishes and verifies member lists. Process layout amended by ADR-044: every deployment talks to peers only through its integration host.
Note (ADR-033, 15 December 2026): the synthetic demo countries SA and AE named below are now Jamaica (JM) and Trinidad and Tobago (TT) in code, tests and configuration.
Date: 15 December 2026
Deciders: Ahmad (08:34 UTC "let's change the mechanism, let's ignore the hub and go just like APEC, however each country will call the other country node for information and validation"; 08:36 UTC "APEC card related to traveller home country, and can be used outside, now what we can do is the same")
Supersedes when accepted: ADR-002 (Hub plus national nodes, profile in the Hub vault), parts of ADR-021 (fan-out from the Hub), ADR-028 decision 1 (attestation requested through the Hub), ADR-030 decisions 3 and 4 (KYC requested by the Hub)

## Context

Today the Hub runs traveller accounts and sign-in, the profile vault, the subject identifier mapping, the catalogue mirror, the CSCA trust store, multi-destination fan-out, status relay to the traveller, data-subject requests, the wallet sign-in for the app, the carrier check fallback and the platform staff console. Nodes hold applications, decisions, authorisations and their own staff. Ahmad wants the Hub out of the mechanism, with each country's node calling the others directly.

**What the APEC scheme actually does (verified).** ABTC is not peer-to-peer. Australia developed "the current central web-based processing system for ABTC applications in 2005", and "in October 2013 the system was moved in-house to the Australian Government's own servers" (APEC, *End to End Review of the ABTC*, 2014, section 3.1.1). The home economy's staff "upload the applicant's basic data onto the core ABTC system and request that the other 18 full member APEC economies" provide pre-clearance (section 2.2). The 2025 performance review still describes "a centralized, web-based platform" that Australia "has played an integral role in developing and maintaining" (APEC, *Performance Review Study of the ABTC Scheme*, 2025, pages 12 and 47). Sources: https://www.apec.org/docs/default-source/publications/2014/11/supporting-continued-growth-in-trade-and-facilitation-end-to-end-review-of-the-apec-business-travel/abtc-final-report_26112014.pdf and https://www.apec.org/docs/default-source/publications/2025/5/225_bmg_performance-review-study-of-the-apec-business-travel-card.pdf.

So "just like APEC" and "no Hub" pull in different directions: APEC's home economy owns the applicant, but the exchange runs through one central system hosted by a member government. This ADR follows Ahmad's explicit instruction (node to node) and keeps from APEC what fits it: the home country owns the applicant.

## Decision (recommended)

1. **Home node owns the traveller.** The traveller's account, sign-in, profile, passports, evidence, consent and name variants live in the node of their nationality (the home node), in its own vault store. A non-member national's profile lives in the node of the participating country they last visited (ADR-030 rule), which is also their vetting country. The mobile app and the traveller portal talk to the home node only.
2. **Applications go home node to destination node.** The traveller applies through the home node; for each chosen destination the home node sends a signed application package directly to that destination's node (same contract as today's submission package), under a subject identifier the home node keeps per destination. Destinations decide independently, send status and decisions back to the home node, and the home node informs the traveller.
3. **Validation calls between nodes.** A destination may call the home node (or any participating node the traveller named) for information and validation: identity evidence, the home-country attestation, passport re-link and continuity notices, and cross-border data requests, each with a purpose and the traveller's consent as today. A destination may also run its own checks (ADR-030 `identityVerification`).
4. **A thin shared directory, no traveller data.** Node-to-node calls need to know who the members are, where their nodes answer and which keys to trust. Recommended: a signed member directory (country, node URL, federation and token keys, participation tier, nationality code, published products) that every node mirrors. It is signed by the members (or by an operator on their instruction) and holds no traveller data, no applications and no keys of travellers. Without it each node must be configured by hand with every other node, which does not scale past a handful of countries. CSCA trust material is published by each country in the directory, as each country owns its root of trust (14 December decision).
5. **What disappears.** The Hub API, the Hub and vault databases, the platform reviewer role over traveller data, the Hub catalogue mirror (replaced by the directory), the Hub's carrier fallback (carriers call the destination node), and the operator's access to traveller data. The operations console becomes the directory administration (members, keys, products) with no traveller screens.

## Impact list

| Today in the Hub | Moves to | Notes |
|---|---|---|
| Traveller accounts, e-mail verification, sign-in, refresh tokens | Home node | Each node becomes an issuer for its travellers; the app must find the home node (directory lookup by nationality, then fixed) |
| Profile vault (personal details, passports, evidence, names, employer) | Home node vault store | Encrypted with the home node's keys; the operator can no longer read it (closes the open vault question) |
| KYC and biometrics at activation | Home node (or visited node) calls its own system | ADR-030 without the Hub hop |
| Duplicate profile check | Home node, exact identity lookup within that country | Duplicates across countries are not detectable; accepted as in ABTC |
| Subject identifier per destination | Home node | Destinations still never see the home node's internal id |
| Multi-destination submission and fan-out | Home node | Same package contract, node-to-node envelope |
| Status relay and notifications to the traveller | Destination node to home node; home node notifies | |
| Home-country attestation | Inside the home node, no request message | Destination still re-verifies the signature |
| Catalogue mirror and country profiles | Shared directory | Each node publishes its own entries, signed |
| CSCA trust store | Each country publishes its CSCA material in the directory | Destinations verify chips against it |
| Data-subject requests, disclosure log | Home node | Erasure requests to destinations go node to node |
| Wallet sign-in for the app (HAIP client) | Home node; credentials still issued by each destination | |
| Carrier check fallback | Carrier calls the destination node | Availability target per destination |
| Payments and platform fee | Unchanged (per destination); platform fee line only if an operator remains | Commercial model question below |
| Platform staff console | Directory administration only | No traveller data |

## Conflicts with earlier decisions

- ADR-002 and the 14 December choice "profile in a Hub vault with per-application push": replaced by the home-node vault.
- SRS 2.3 and 3.3 (Hub plus nodes), FR-ID (Hub vault), FR-FED (Hub as relay), section 19 data residency rows: need a v1.6 rewrite.
- Investment review and commercial model: the operator no longer runs a data platform; revenue would come from licensing and operating nodes for governments and from the directory service, not from a platform holding traveller data.
- Non-member nationals: their profile is held by a foreign government (the visited country). That needs that country's legal basis and the traveller's explicit consent.
- Privacy: the home government sees every application its citizen makes to other countries. In ABTC the home economy does too, but VNTI's direct applications (ADR-028) did not require it.
- A country without a node cannot host its citizens' profiles; the pilot countries SA and AE are both nodes, so the pilot is unaffected.

## Questions for Ahmad

1. Shared directory (recommended), or every node configured by hand with every other node?
2. Who signs the directory: each member for its own entry (recommended), or an operator on the members' behalf?
3. Is a platform fee line still wanted once there is no Hub operator?

## Plan once accepted

1. SRS v1.6 and this ADR accepted; ADR-030 decisions 3 and 4 restated node-local.
2. Directory: contract, signing, mirror in every node, replacing catalogue, country profiles and trust store in the Hub.
3. Traveller accounts and profile vault in the node host (a node vault store per node), moved services from the Hub.
4. Submission fan-out and status from home node to destination nodes; subject mappings; consent.
5. KYC by the home or visited node (ADR-030 code, reworked from the parked patch).
6. Portals: the traveller portal points at the home node chosen by nationality; the app finds its node from the directory.
7. Remove the Hub API, Hub databases and Hub-only tests; rewrite the end-to-end tests on two nodes, each home to its own nationals and destination for the other's.
