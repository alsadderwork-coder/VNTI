# ADR-032: Operator fee, per-country integrations and member lists kept by each country

Status: Accepted for implementation (15 December 2026). Directions decided by Ahmad; the details marked "assumption" are overturnable (hand-over A64 to A71). Country integration projects amended by ADR-044: each is now a gRPC Business host named after the country (`Vnti.Business.Jamaica`), no longer a library loaded into the API.
Note (ADR-033, 15 December 2026): the synthetic demo countries SA and AE named below are now Jamaica (JM) and Trinidad and Tobago (TT) in code, tests and configuration.
Date: 15 December 2026
Deciders: Ahmad (09:28 and 09:33 UTC, answering the two questions ADR-031 left open)
Amends: ADR-031 decision 4 (one shared member directory), SRS FR-PAY-001, FR-PAY-008, FR-PAY-009, FR-INT (adapter placement)

## Context

ADR-031 removed the Hub. Two things a central party used to settle were left open:

1. **Fees.** Each node has its own payment adapter, and products could carry a `platform` fee line set by the destination. With no operator in the flow, nobody owned the platform fee or collected it.
2. **Member directory.** One trust bundle listed every member's deployments and keys. Someone had to assemble, sign and distribute it.

Ahmad, 09:28 UTC: "we will take the fee and handle it to each country, but even this will be by integration, we will settle this, ... all the fees will be from our side not from their side, and we will add our fees also"; "each country will have the ability to assemble, sign and distribute the list of members and their keys, however all the countries have the ability to verify the other countries' keys by integration".

Ahmad, 09:33 UTC, correcting the first reading (one operator merchant of record): "each country has its own merchant, and it might have a different integration point so I will not apply all the same integration, also for the code base I would like to create a business folder, I will add projects inside it, for each country will be a project that will handle its own integration services, like local CID, payment integration...etc"; and "yes I agree on the key verification" (country root, fingerprint confirmed out of band).

## Decision

### A. Fees on our side, each country's own merchant and integrations

1. **One project per country under `Platform/Business`.** `Vnti.Business.<CC>` (for the pilot `Vnti.Business.SA` and `Vnti.Business.AE`) holds that country's integration adapters: payment, identity verification (the local civil ID or KYC provider), screening, SLTD, border system, notifications, financial evidence. Each implements the provider ports of `Vnti.Core` and registers them through one entry class implementing `ICountryIntegrations`. Both of the country's deployments (its node and its home service) load it, chosen by `Deployment:CountryCode`. A country without a project gets the default simulator adapters. The pilot projects wire the simulators with country-specific settings; real integrations replace them one by one.
2. **Each country is its own merchant.** The traveller pays through the destination country's payment integration (its merchant, its gateway address). There is no shared payment service.
3. **Fee lines are computed by VNTI.** The node prices every application from the product's fee lines (destination's) plus the operator's platform fee line, so the quote, the itemised display, the ledger and the settlement report are VNTI's, whatever gateway the country uses (FR-PAY-013 unchanged).
4. **The operator sets its fee.** The platform fee comes from a fee schedule signed by the operator root (typ `vnti-platform-fee+jwt`: country, currency, amount, optional expedited amount, label, account code, tax rate, version), given to each node as a file and verified against the operator root the node pinned. The node adds it as a line with recipient `platform` (code `vnti-service-fee`) when at least one government line is charged. Products may no longer declare `platform` lines (assumption A65). A node without a schedule charges no platform fee and logs it.
5. **Settlement of the operator's share by integration.** The country's merchant collects the whole amount. The node's ledger already separates government and platform lines (FR-PAY-008). The node issues a platform settlement statement per period (platform lines collected, refunded, charged back, tax), signed with its federation key, for the country to pay the operator; how it reaches the operator and how the money moves is the country project's integration and the commercial agreement (assumption A66). The operator verifies the signature against the member list.
6. **What the operator sees.** Fee totals per period and line, no traveller data (assumption A67).

### B. Each country keeps and publishes its own member list

1. **No single directory owner.** Every deployment (each node and each home service) publishes the member list it holds at `GET /federation/v1/members`: the signed trust entries and revocations it currently accepts, with the list itself signed by the publishing deployment's federation key. Each entry is still signed by its own country's root, so a publisher cannot invent or alter another country's keys.
2. **Membership is each country's own decision.** A deployment accepts an entry only when its country's root is pinned locally (`Federation:PinnedRootsPath`, set out of band at onboarding with the fingerprint confirmed directly with that country). Adding a new member country is therefore a local act by each country: pin its root. Whether that pin needs dual control in the operations console is left for later (assumption A69). Peer addresses stay configuration; entries do not carry them yet.
3. **Verification by integration.** A background job fetches the member list from every known peer on a schedule, checks the list signature against the publisher's own entry, and loads entries and revocations that verify against pinned roots. Newer entries replace older ones as today (rotation); revocations apply at once. When two publishers give different current keys for the same deployment, the job records a conflict, keeps the keys it already trusted, and shows the conflict on the federation health endpoint and in the log (assumption A70).
4. **The shared bundle becomes a bootstrap.** A deployment needs its pinned roots, its own entry and the address of at least one peer. The trust bundle file still works and is still how the local stack and Helm start, but nothing depends on one party assembling it.
5. **The operator root.** Nodes pin the operator root only to verify the platform fee schedule (assumption A68). It signs no deployment entry and has no authority over any country's entries.

## Consequences

- Payment integrations stay per country, as before ADR-032; only the platform fee source and the statement are new.
- The operator depends on each country to pay its share; the signed statement makes the amount verifiable, not collectable.
- Every country's integration code is in one repository and every image carries all country projects (no secrets: credentials stay in each country's secret store). A country that wants its integration code private needs its own build; noted as assumption A71.
- Member lists can diverge between countries by design: each country decides whom it trusts. A traveller of country X applying to Y works only when Y trusts X's home service.

## Not in this ADR

- Real gateways and payout rails (simulated).
- A user interface for the operator's fee schedule (signed with `Vnti.TrustTool`).

## Amendment (15 December 2026): revenue base case

Ahmad, 13:36 UTC, answering the re-run investment review: "its Revenue base case and standalone business".

- **Contract revenue is the base case.** The operator earns from contracts with each member government: licence, integration and managed operation. The per-application platform fee line (`vnti-service-fee`) and its signed periodic statement stay in the product, but the business case treats them as upside: the statement proves the amount owed, it does not collect it. Where a country's law and merchant allow it, the fee may be split at source in that country's own payment integration (its Business project), which is a contract matter for that country.
- **VNTI is a standalone business**, not an AMAN product line. The products stay technically independent of AMAN (CLAUDE.md section 2); this records the commercial decision.
- No code change follows from either decision. A66 is amended; the fee schedule and statement keep working as before.


## Amendment (22 December 2026): operator collection per country (ADR-073)

Each country's own merchant (A.2) is now the default collection mode, `country`, not the only one. A node in
`operator` mode opens its checkouts through the operator payment service, which collects, keeps the platform lines
and settles the government lines with the country by statement. The signed platform statement above stays for
countries in `country` mode.
