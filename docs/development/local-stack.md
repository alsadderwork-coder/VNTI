# Running the VNTI pilot locally

The local stack runs the P0 pilot on one machine with Docker: by default four member countries, Jamaica JM, Trinidad and Tobago TT, Barbados BB and Jordan (JO, ADR-050: a simulated member with a civil register and PKD page); the other Caribbean countries (Guyana GY, Bahamas BS, Haiti HT, Suriname SR, Belize BZ) and the ten African countries are added with switches (see below, ADR-062), each with a traveller home service (its own databases and traveller portal) and a National Node (ADR-031, no central Hub), simulators for every external provider, the traveller portal, and one government portal per country with case work and, ADR-052, the Citizen profiles section that replaced the operations console. Everything uses synthetic data and development keys generated on first start.

To host the same stack as an internet-facing demo on one Hostinger VPS, see [deployment/hostinger.md](../deployment/hostinger.md) (ADR-036).

## Requirements

- Docker Desktop (or Docker Engine) with Compose v2.
- About 4 GB of memory for Docker for the default three countries, 10 GB for all nine (on Windows, Docker gets half of the PC's memory unless `%UserProfile%\.wslconfig` sets `[wsl2]` `memory=`). First build downloads the .NET 10 SDK, Node 22 and PostgreSQL 17 images.

## Start

From the repository root:

```bash
docker compose -f Platform/Cloud/docker-compose.yml up --build -d
```

The default set (ADR-062, amended 22 December 2026 at Ahmad's request) is Jamaica, Trinidad and Tobago and Jordan: 3 countries, 26 containers by count (not measured since the change; the four-country set used about 2.7 GB). They cover every ADR-074 case: Jordan as home, TT with a destination fee, JM free with entry rights for Jordanians. Barbados, Guyana, the Bahamas, Haiti, Suriname and Belize run with the `caribbean-all` profile; the nine countries are 68 containers and used about 6 GB (measured 18 December 2026). When Docker runs short of memory, services of some countries do not start and those countries are missing from the traveller's "Choose your nationality" list; on Windows the Docker engine itself may stop ("timed out dialing Hyper-V socket"). With a 16 GB Windows PC, set `memory=10GB` in `%UserProfile%\.wslconfig` under `[wsl2]` and run `wsl --shutdown` before starting all nine.

```bash
VNTI_COUNTRIES=JM,TT,BB,GY,BS,HT,SR,BZ,JO docker compose -f Platform/Cloud/docker-compose.yml --profile caribbean-all up --build -d
```

The ten African countries (Kenya KE, Rwanda RW, Uganda UG, Ghana GH, Nigeria NG, Senegal SN, Côte d'Ivoire CI, Angola AO, Zambia ZM, South Africa ZA; ADR-060) run with the `africa` profile; all 19 countries are 136 containers and used about 13 GB, so they need a machine with 24 GB or more:

```bash
VNTI_COUNTRIES=JM,TT,BB,GY,BS,HT,SR,BZ,JO,KE,RW,UG,GH,NG,SN,CI,AO,ZM,ZA docker compose -f Platform/Cloud/docker-compose.yml --profile caribbean-all --profile africa up --build -d
```

Every country runs on the simulators only: each Business host connects its payment, KYC, border, national ETA, screening, SLTD, financial evidence, card print and notification adapters to the simulators.

Only the country names, codes and currencies are real; products, fees, legal citations and people are synthetic. If you change `VNTI_COUNTRIES` after a first start, delete `Platform/Cloud/secrets/` so the keys and member lists are generated for the new set.

Start order is handled by the compose file: `devsetup` writes keys, the trust bundle and per-service settings into `Platform/Cloud/secrets/` (git-ignored, kept between runs), PostgreSQL creates one database per store, `migrator` applies the SQL migrations, then the home services, nodes, simulators and web apps start. Each node seeds its sample product, officer accounts and two verifiers, and publishes the product to every home service's catalogue.

Sign-in details: `Platform/Cloud/secrets/credentials.txt`, and on each sign-in page under "Test users" (development only, ADR-029): choose one to fill the form. Each destination has an officer and two supervisors, and the platform has two reviewers, so dual-control steps can be tried. Each country also has a Technical Admin (`technical-admin@<cc>.vnti.test`, role `technical-admin`) holding every staff permission of that country, citizen profile work included; dual control still needs a second person.

Country seed packs (ADR-042, ADR-050): the files are `Platform/Backplane/Vnti.Admin/Data/Seeds/<CC>-<yyyyMMddHHmm>.CountryPack.json`. DevSetup sets `Seed__CountryPack=true`, so each node also publishes its seed file's `pack`: since ADR-053 that is the home approval service, settings and notification templates; the destination service is the one pre-clearance service. The earlier extra services (for example JM-VISA-PTA and JM-TRANSIT, TT-EVISA, BB-FFM, SR-ENTRY-FEE) are in `Vnti.Admin/Data/Examples`; their HTTP steps call the simulated national register (`/national/v1/{country}/history`, `/entry-fee`, `/free-movement`, `/arrival-card`). The content says which rules come from which public source; fees, documents and translations are synthetic. Each part of a file is applied once and recorded in the node's `seed_history` table with its checksum; a file changed after it was applied is logged and not applied again (reset the stack to apply it). `dotnet Vnti.Admin.dll seed status [CC]` lists the files and, with `VNTI_MIGRATOR_CONNECTION` set to a node database, which parts are pending, applied or changed.

Demo data is off on the local stack since 25 December 2026 (Ahmad), so a start does less work; the stack begins without travellers. To have them, start with `VNTI_DEMO_TRAVELLERS=true` (PowerShell: `$env:VNTI_DEMO_TRAVELLERS="true"` before the command), which also lists them on the traveller sign-in pages, or press "Create them now" on http://localhost:5300/seed. Switching it off does not delete travellers a stack already has. The hosted demo has them on (hand-over O56).

With the switch on: about four minutes after start the simulators have created 12 demo travellers (demo01@travellers.vnti.test to demo12@travellers.vnti.test) with applications to JM, TT or both. Nationals of a member in the stack (JAM, TTO, JOR) register at their own country's home; the others, including a Syrian (SYR, the non-member nationality of the demo), are spread over the homes as visitors; most are paid, the JM officer has granted three and refused one, and the rest wait in the queues (one with a possible watchlist match). A demo traveller who is not a national of a member in the stack also applies to the country that holds their profile, which decides first (ADR-051). Progress, including travellers that could not be completed, and a re-run button: http://localhost:5300/seed; a re-run skips travellers whose account already exists, so reset the stack to create them again.

Upgrading from an earlier version of the stack: run `docker compose -f Platform/Cloud/docker-compose.yml down -v`, delete `Platform/Cloud/secrets/`, then start again. All local data is synthetic. `devsetup` stops with this instruction when the secrets folder was written for an older layout (file `secrets/stack-version`), because old secrets lack the settings of newer services and their database password belongs to the old volume. The migrator creates any store database that is missing (for example a country added later), so PostgreSQL no longer depends on a fresh volume.

Upgrading to the changes of 23 December 2026 (SRS v3.22): `up --build -d` runs the new migrations and is enough to start. A reset is recommended, because country settings are versioned and a stack that saved a 24-hour trip window keeps it, and demo travellers verified earlier have no photos.

Operator collection (ADR-073): every node collects through its own merchant unless the stack is started with `VNTI_PAYMENT_COLLECTION=operator`, for example `VNTI_PAYMENT_COLLECTION=operator docker compose up -d`; checkouts then belong to the merchant "VNTI operator" and the operator portal lists each payment and prepares settlement statements. One country can differ by setting `Payments__Collection` in its `node-<cc>.env`. A stack from before ADR-073 needs `docker compose up devsetup migrator` (adds `operator.env`, the operator keys and accounts, and the operator database) and then `up -d` to recreate the home services, which now pull the shared home page content every 5 minutes.

A stack from before ADR-047 (access between countries) needs no reset: `up --build -d` is enough. `devsetup` adds one `country-grants-<cc>.json` per country and a few lines to each `node-<cc>.env` (among them a second country administrator, `admin2@<cc>.vnti.test`, who can approve what the first one creates), `migrator` applies Node 0032 and Home 0010, and each node then seeds the grants it gave and the credentials it received. If the stack runs under another project name, pass the same `-p <name>`.

Access between countries: government portal, *Integration clients*, signed in as a country administrator. The demo countries have granted each other everything from private addresses. On the very first start of an empty stack the first messages wait for these grants: another country's products appear after about 10 seconds, its profile within 30. To see a refusal, suspend a grant in one country and look for `federation.grant.refused` in its audit trail; after reinstating and approving it the waiting messages arrive on their own.

| Address | What |
|---|---|
| http://localhost:3000 | Traveller portal of the JM home service (JAM nationals, and non-member nationals who last visited JM) |
| http://localhost:3003 | Traveller portal of the TT home service (TTO nationals, and non-member nationals who last visited TT) |
| http://localhost:3001 | Government portal of JM: case work as destination (every case goes to an officer) and, ADR-052, the Citizen profiles section of the JM home service (profile reviewer: possible duplicates, identity continuity, data subject requests, audit; profile administrator: trust store). One staff account per person; accounts `officer@jm.vnti.test`, `reviewer@jm.vnti.test`, `profiles-admin@jm.vnti.test` and so on, listed on the sign-in page |
| http://localhost:3002 | Government portal of TT (auto-grant when every finding is satisfied), with the TT Citizen profiles section |
| http://localhost:5300 | Simulators: mailbox, payment pages, outage switches, verifier |
| http://localhost:3020 | ADR-073: operator portal (the platform operator's own site): Countries and Content (the shared traveller home page); Overview, Payments and Settlement only when the stack runs with `VNTI_PAYMENT_COLLECTION=operator`. Accounts `admin@operator.vnti.test`, `finance@operator.vnti.test`, `content@operator.vnti.test`, listed on the sign-in page. API on http://localhost:5600 |
| http://localhost:5300/payments, /identity, /capture | ADR-056: the SimPay checkouts (test cards 9000 0000 0000 0001 approved, ...0002 declined, ...0003 asks for 3-D Secure code 123456; after a payment SimPay returns with `?paid=<checkout>`, a hint for the portal to show "Confirming payment" until the signed webhook has arrived), the SimID Verify identity sessions and, SRS 6.28, its hosted capture page for the home identity check (opened by the traveller portal, not directly) |
| http://localhost:5300/national-console, /border-console | ADR-056: the simulated national ETA register (revoke or suspend) and the border and airline feeds (crossing, airline event, booking), each showing the node's answer |
| http://localhost:3010, 3017 | Jordan (ADR-050): traveller portal (JOR nationals, and visitors), government portal. Home API 5109, node 5209, integration hosts 5119 and 5219 |
| http://localhost:5300/checks | Watchlists and stolen documents (synthetic): each country's national watchlist, the shared UN list and SLTD, per-country service switches and the queries each country made. Kept in `vnti_simulation`. See docs/development/country-adapter-sample.md |
| http://localhost:5300/registry/jor | Jordan's simulated civil register and PKD page (ADR-050), described below |
| http://localhost:5300/test-data | ADR-091, local tests only: delete a traveller with everything in every country, to register the same person again. The register, CSCA, CRL and audit logs stay |
| http://localhost:5300/residence/jo | Residence permit register of a member country (ADR-061, synthetic, in memory); change `jo` to any member code |
| http://localhost:5300/pkd/v1/masterlist.ml, /pkd/v1/download.ldif, /pkd/v1/download.pem | ADR-057: synthetic PKD of the demo countries, for the government portal's PKD page (`/profiles/pkd`, add a source with address `http://simulators/pkd/v1/masterlist.ml`) |
| http://localhost:3004, 3011 | Barbados: traveller portal, government portal. A full member since ADR-053, with its own BB-PRECLEARANCE service |
| http://localhost:5101 to 5109 | Home service APIs, in the order JM, TT, BB, GY, BS, HT, SR, BZ, JO (ADR-031: there is no Hub) |
| http://localhost:5201 to 5209 | Node APIs (main hosts), same order |
| http://localhost:3005 to 3009, 3012 to 3016 | GY, BS, HT, SR, BZ: traveller portals, government portals (same order) |
| http://localhost:5111 to 5119, 5211 to 5219 | ADR-044: integration hosts of the home services and nodes (federation, member list, webhooks, callbacks, feeds), same country order; the simulators and the other deployments call them inside the compose network, the ports are for inspection only (the hosted demo publishes none) |
| (not published) | `business-<cc>`: the country's Business host (gRPC adapters to outside systems), called only by that country's main and integration hosts |
| `--profile africa` | KE, RW, UG, GH, NG, SN, CI, AO, ZM, ZA in that order: traveller portals 3101 to 3110, government portals 3111 to 3120, home APIs 5121 to 5130 (integration 5131 to 5140), nodes 5221 to 5230 (integration 5231 to 5240) |
| localhost:5433 | PostgreSQL (user `vnti`, password in `secrets/postgres-password`) |

### With Redis and Kafka (ADR-043)

Both are off by default, as on the demo server. To run the stack the way production does, switch both on and start
their containers with the `redis-kafka` profile:

```
VNTI_REDIS=true VNTI_KAFKA=true docker compose -f Platform/Cloud/docker-compose.yml --profile redis-kafka up --build
```

Each home service and node then caches through Redis and sends its own workflow and notification messages through
its Kafka topic (`vnti.node-JM.local`, `vnti.home-JM.local`, ...). `GET /health/ready` on a home or node shows both
connections. Switch them on together: Kafka on without the `kafka` container leaves local messages waiting in the
outbox until it is reachable.

OpenSearch (ADR-045) is a third switch, also off by default. With it on, every committed change to a case,
authorisation or traveller profile is indexed in that country's own indices, and officers can search cases
(`GET /api/countries/{cc}/search/cases?q=...`):

```
VNTI_OPENSEARCH=true docker compose -f Platform/Cloud/docker-compose.yml --profile opensearch up --build
```

After switching it on for an existing stack, rebuild the indices once with `POST /api/countries/{cc}/search/reindex`
(node, permission `settings.manage`) and `POST /api/platform/search/reindex` (home).

## Smoke test

With the stack running, check every service and one traveller end to end (Node 22, no install needed):

```
node Platform/Cloud/ops/smoke.mjs
VNTI_COUNTRIES=JM,TT,BB,GY,BS,HT,SR,BZ,JO,KE,RW,UG,GH,NG,SN,CI,AO,ZM,ZA node Platform/Cloud/ops/smoke.mjs   # with the caribbean-all and africa profiles
```

It checks the health of each home service, node and the simulators, each node's member list, the sign-in pages of
the portals, the potential countries page, an officer sign-in per country and a citizen profile reviewer's node token read at that country's home service. Then a new
synthetic traveller registers at the first country's home service, verifies the e-mail, completes the profile, applies
to the second country and pays; the destination's case history must show that the payment moved the case into
assessment; the case is granted there (by the workflow's auto-grant or by the officer) and the traveller sees the
grant at home. An auto-grant can follow within about a second, so the traveller's status may go straight from payment
required to granted between two polls. Exit code 0 means every check passed. Synthetic data only; never run it against a
real deployment.

## Walkthrough

1. Traveller portal: create an account. The 6-digit code arrives in the simulator mailbox (http://localhost:5300/mailbox).
2. Profile: enter personal details (3-letter nationality code, for example JOR), add a passport (3-letter issuing state, any number), Save, then Verify identity: the portal opens SimID Verify's hosted capture page (http://localhost:5300/capture), where you read the chip, take the simulated selfie and choose the outcome; it brings you back to the profile, which becomes Active (a JOR passport passes only when the person is on http://localhost:5300/registry/jor). Payments work the same way: after submitting, the portal goes straight to the SimPay page and paying returns to the portal (SRS 6.28).
3. Apply: choose both destinations, answer the questions, give consent and submit. Each destination creates its own application and sends a quote.
4. Applications: pay each one on the simulated checkout page. TT grants automatically when every rule is satisfied; JM goes to an officer.
5. Government portal JM: sign in as the JM officer, open the case under Under Review, claim it, then grant, refuse or request information. The traveller sees the result and the signed credential.
6. Verification: on http://localhost:5300/verifier choose a carrier or border verifier and enter the passport number and issuing state. Carriers get valid or not valid; border verifiers also get the authorisation number, product and holder name.
7. Supervisor pages (sign in as a supervisor): dashboard with CSV export for a period, revoke, suspend or reinstate authorisations, create product versions and submit them for publication (the other supervisor approves), register verifiers, check the audit chain.
8. Reconsideration: refuse an JM case as the officer. The traveller asks for reconsideration from Applications; a supervisor (not the officer who refused) claims and decides it.
9. Cross-country request: in the TT portal open any TT application and use "Ask another participating country" with country JM. In the JM portal a supervisor opens Country requests, chooses which scopes to release and records the decision. The TT case then shows the released data with a verified signature.
10. Your data (traveller portal): download the JSON export or ask for a correction, restriction or deletion. A platform reviewer decides it in the government portal under Citizen profiles, Data requests. "Who received your data" lists each destination application, released cross-country answers and each carrier or border check (TT's sample configuration withholds nothing; set `Disclosure__Withhold__border` on a node to try withholding).
11. Arabic: use the language link in either portal's header. Both portals are fully translated, right to left; the traveller's choice also sets the language of their notifications.
12. Wallet: a granted application shows "Add to a wallet" with an `openid-credential-offer://` link. The issuer metadata is at http://localhost:5202/.well-known/openid-credential-issuer and the status list at http://localhost:5202/statuslists/1. `Platform/Tests/Vnti.IntegrationTests/EndToEnd/WalletAppFlowTests.cs` runs the mobile wallet's code against a node. To try the app on an Android device or emulator: build it with `scripts/build-mobile.sh` (needs the `maui-android` workload and the Android SDK), set `Node__PublicBaseUrl=http://<your computer's LAN address>:5202` in `node-tt.env` so the offer names an address the phone and the other containers can both reach, restart `node-tt`, and deploy a Debug build (`dotnet build -t:Run -f net10.0-android` in `Platform/Mobile/Vnti.Wallet.App`). Open the offer link on the phone, or paste it into the app; Debug builds accept plain http, Release builds refuse it.
13. Policy simulation: on a supervisor's Products page, Simulate runs synthetic cases against that version and the published one and marks what changed.
14. Staff: sign in as the country administrator (admin@jm.vnti.test) to invite, change roles of, deactivate and unlock officer accounts; invitations arrive in the simulator mailbox. In the government portal's Citizen profiles section, profile administrators (profiles-admin@jm.vnti.test) manage the CSCA trust store; the country administrator gives the profile roles on the Staff page.
15. Movements: TT and JM officers see border feed discrepancies under Movements; post synthetic crossings to the simulator (`POST http://localhost:5300/border/v1/{country}/crossings`, described on the simulator home page), which signs and forwards them to the node.
16. Notification templates: a supervisor opens Notifications in the government portal and saves a template for an event and language; the next status change of that event uses it (simulator mailbox).
17. Disputes (fees are not refundable, ADR-084): `POST http://localhost:5300/payments/v1/checkouts/{id}/dispute?outcome=opened|won|lost` raises a dispute.
18. Decision targets and carrier service level: products show their standard and expedited targets; the applications list shows each case's due time and the dashboard counts decisions within target. The Verifiers page sets the carrier availability target and fallback; switch "carrier-link" off on the outages page to see a carrier check return the fallback from the node.
19. Wallet presentation (OpenID4VP): `POST /api/countries/{CC}/presentations` with a verifier token returns an `openid4vp://` request for a QR code; `PresentationTests.cs` shows a test wallet answering it.
20. Load test: `Platform/Tests/load/pilot.js` (k6), see `docs/deployment/load-test.md`.
21. APEC-style features (ADR-028). Home attestation: a traveller with nationality TTO and a TTO passport asks for one under Profile; a TT supervisor issues it under Home attestations; an application to JM (which accepts attestations) then carries it, and JM's case shows it. Card: Card in the traveller portal (printable) or the Card tab in the app. Apply offers "Select all destinations" and a priority box per destination. Employer: add it under Profile before applying to JM, change it after a grant, and the JM case shows an employer-change review. Renew and "Lost or replaced phone?" are on Applications. Lanes-only: set `Node__Programme__Participation=lanesOnly` in a node's env file and restart it; the home services then list that country as lanes only and accept applications to it only for lane enrolment products. The expiry reminder goes out from the home service's job (`Jobs__IntervalSeconds`) 90 days before expiry.

22. Market entry features (ADR-033). Since ADR-053 every country seeds one service, VNTI pre-clearance (multiple entry); the earlier research products, including Barbados's lane enrolment with a national ID card (BB-LANES) and the visa-type services, are kept in `Platform/Backplane/Vnti.Admin/Data/Examples/<CC>.ExtraProducts.json`. To try one, paste it into a government portal's service editor (JSON view) and publish it with two supervisors. ID card: add a national identity card (type ID, TD1) under Profile next to the passport; a published BB-LANES then offers a choice of travel document. Lane enrolment: apply to BB-LANES; the card and the border check say "no visa effect". Lane recognition: a wallet presentation to a JM border verifier of a lane credential answers `lane-recognised` with its issuing country, never "authorised". Legal basis: the Products page of each government portal shows the register (SYNTHETIC in development); remove one `Node__LegalBasis__Exchange__<CC>` line from a node env file and restart to see publication blocked and that country's travellers refused. National ETA link: Guyana's GY-PRECLEARANCE is linked to the simulated national system (`GET http://localhost:5300/national/v1/GY/authorisations/{number}`); switch the outage `national` on at http://localhost:5300 to see `pending-national` until it is back.

23. First-time visitors (ADR-034). Register at the Jamaica traveller portal with a non-member nationality (for example KEN) and choose "the member country I will visit first" under Profile. Apply to JM and pay: JM's workflow branches on `firstVisit` to its destination identity step, and the application shows "Verify my identity", which opens the simulated provider session (http://localhost:5300/identity/...). Complete it; the case then reaches the JM officer. After the grant the border check says first arrival and no fast-track lanes; post an entry with `POST http://localhost:5300/border/v1/JM/crossings` and the traveller becomes a visited traveller. The designer in the government portal offers the activity "Destination identity check" and the condition "Applicant is a first-time visitor".

24. Card issuance (ADR-035). Every seed product that takes applications ends with the workflow step "Issue the traveller's card". After a grant (TT automatic, JM by the officer), Card in the traveller portal shows the VNTI pre-clearance card front and back with its number `VNTI-<home>-...`. Nothing prints by itself (ADR-082): once every country has decided, "Order printed card" asks for the delivery address. The simulated bureau lists orders at http://localhost:5300/print; open one to see the printed card and mark it printed, dispatched, delivered or failed. The home service reads the new state in its scheduled job (`Jobs__IntervalSeconds`) or when the traveller opens Card. A further order makes the next card version once no order is open. In the Android app "Add to Google Wallet" (`docker compose up devsetup` and new home containers add its setting to an older stack) opens the simulator's page at /google-wallet/save with the pass; a real issuer account goes into `PhoneWallet__IssuerId` and `PhoneWallet__ServiceAccountKeyPath`. A refusal records the step as skipped. Printed cards are on in the demo (`Programme__PhysicalCard__Enabled=true` in each `home-*.env`); without it the card is wallet-only.

25. Residents and partial verification (ADR-061). Sign in to the Jordan traveller portal as a Syrian demo traveller (demo10, Lina Khatibeh) and, on Profile, choose "I live in Jordan with a residence permit it issued" with permit `JO-RP-10` (every member seeds `<CC>-RP-<demo number>` for its non-member demo travellers; `<CC>-RP-EXP` is an expired one). A wrong number, name or an expired permit is refused with the register's reason. Add your own synthetic permits on http://localhost:5300/residence/jo. A resident is verified; Jordan decides first and its approval ends when the permit does. Anyone else who is not a member's citizen is partially verified (officers see it on the case, the border check says so) until a member border records their first entry. In a country's government portal, Settings, Applications, untick "Take applications from travellers not yet confirmed in person" (second administrator activates): its traveller portal then marks that country "After an in-person check" on the apply page and refuses a submission naming it before any payment.

## Test triggers in the simulators

| Input | Effect |
|---|---|
| Passport number starting `FAKE` | Document authenticity fails |
| Passport number starting `NOCHIP` | No chip present |
| Passport number starting `BADCHIP` | Chip Passive Authentication fails |
| Passport number starting `LOST` | SLTD match (reported lost or stolen) |
| Surname containing `WATCH` | Screening possible match (officer review) |
| Surname containing `SANCTION` | Screening match |
| Face token containing `spoof` | Liveness fails |
| Face token containing `lowmatch` / `nomatch` | Face match 0.82 / no match |
| Same face token on two profiles | Duplicate review in the government portal, Citizen profiles |
| http://localhost:5300/outages | Take a provider down: its checks become Unavailable, never clear |

## Android app on a phone

The traveller app (`Platform/Mobile/Vnti.Wallet.App`, ADR-027) runs against this stack. CI only compiles it; it has not been run on a device yet (hand-over O5).

1. Find this computer's address on the Wi-Fi network the phone uses (for example `192.168.1.20`). The phone must reach ports 3000, 3003, 5101, 5102, 5201, 5202 and 5300 on it; allow them in the computer's firewall.
2. Start the stack with that address so issuer URLs, the wallet sign-in page and payment pages point at it. The address is written only when the secrets are generated, so on an existing stack reset first (see Reset, including deleting `Platform/Cloud/secrets/`):

   ```bash
   VNTI_PUBLIC_HOST=192.168.1.20 docker compose -f Platform/Cloud/docker-compose.yml up --build -d
   ```

   (PowerShell: `$env:VNTI_PUBLIC_HOST="192.168.1.20"` first.) The containers call the nodes' public addresses for payment webhooks, so Docker must be able to reach that address too, which it normally can.
3. Build and install the app with the phone connected by USB and developer mode on: from Visual Studio (Android target), or `dotnet build Platform/Mobile/Vnti.Wallet.App -t:Run -f net10.0-android`. That needs exactly one workload, `dotnet workload install maui-android`, plus the Android SDK and a JDK (Visual Studio's ".NET Multi-platform App UI development" installs both; otherwise pass `-p:AndroidSdkDirectory=<sdk folder>`). No Tizen, iOS or Windows workload is needed. `scripts/build-mobile.sh` also builds the shared `net10.0` library target, which is opt-in (`VntiSharedTarget=true`).
4. In the app, press "Test build · server ... · Change" at the bottom of the first screen and enter this computer's address, for example `192.168.1.20` (no `http://`, no port). The defaults are `10.0.2.2` on the emulator and `localhost` on a phone, for a phone on the cable (next section). After sign-in, Settings can also take a full address for one country.
5. Register or sign in, add a passport, verify identity (needs the real provider, next section; the app has no simulated selfie), apply, pay in the browser, and add the granted authorisation to the wallet. Verification e-mails and wallet codes arrive in the simulator mailbox (port 5300).

Local settings differ from deployments on purpose: the home services accept software holder keys and devices with an unlocked bootloader, and nodes accept any key storage level. The Android emulator's key attestation is not expected to chain to Google's roots, so use a phone for anything beyond the screens.

### Phone on the USB cable, without a shared network

The phone's `localhost` can be carried to this computer over the cable. With USB debugging on and the phone connected:

```powershell
foreach ($port in 5101, 5102, 5109, 41101, 5300) { adb -d reverse "tcp:$port" "tcp:$port" }
```

These are the home services of JM, TT and JO, the Face API and the simulators. A test build uses `localhost` on a phone by itself, so nothing is typed in the app. Repeat the command after the cable was unplugged. For the face check set `VNTI_KYC_PUBLIC_URL="http://localhost:41101"` in the next section. Payment pages and adding to the wallet use the public addresses written with the secrets. Over the cable they need secrets generated without `VNTI_PUBLIC_HOST` and their own ports forwarded too (traveller portals, nodes); that has not been tested.

### The phone's screen and keyboard on the computer

The app blocks screenshots and mirroring on a real phone (ADR-028). A test build can leave that out:

```powershell
dotnet build Platform/Mobile/Vnti.Wallet.App -t:Run -f net10.0-android -p:VntiAllowMirroring=true
```

Then `scrcpy --keyboard=uhid` (`winget install --exact Genymobile.scrcpy`) shows the phone and passes on the computer's keyboard. Everything the app shows, passport data included, is then visible in the mirror, in recordings and in a shared screen. Build again without the property afterwards. A release build ignores it. The property is removed before a real deployment (O66).

## Real identity check on the phone (ADR-075)

The Android app checks the face with Regula Face SDK against a Face API that runs next to the stack. Without it the app reads the chip but says the country has not connected its identity provider. The web portal keeps the simulator.

1. Get a Face SDK web service licence for your own test, file `regula.license`, from the [Regula Client Portal](https://client.regulaforensics.com/) (My Licenses: a free trial of 30 days and 2,000 checks; see [licensing](https://docs.regulaforensics.com/develop/face-sdk/overview/licensing/)). It is an online licence, so the Face API container needs internet access. Save it as `Platform/Cloud/secrets/regula.license`. That folder is git-ignored: never commit the licence.
2. Start the stack with the `kyc` profile (PowerShell, with this computer's address on the phone's network):

   ```powershell
   $env:VNTI_PUBLIC_HOST="192.168.1.20"
   $env:VNTI_KYC_URL="http://face-api:41101"
   $env:VNTI_KYC_PUBLIC_URL="http://192.168.1.20:41101"
   docker compose -f Platform/Cloud/docker-compose.yml --profile kyc up --build -d
   ```

   The Face API image is about 1.1 GB to download. Allow port 41101 in the firewall for the phone.
3. Check it: http://localhost:41101/api/ping must show your licence id and a `valid-until` date. `FACER_NO_LICENSE` means the licence was not accepted; `docker compose -f Platform/Cloud/docker-compose.yml logs face-api kyc-setup` says why.
4. In the app: add the passport, Verify identity, hold the passport to the phone, then follow the face check. The passport's CSCA must be in the trust store of that country (see "Testing a real passport chip" below), or the face is not compared.

Use your own face and passport only, on your own computer. The selfie stays in this stack's RustFS until the check is judged, then it is deleted. A stolen session is of no use: the reference is bound to the account and works once.

## Jordan's civil register and PKD page (ADR-050)

http://localhost:5300/registry/jor is the simulated civil register and passport PKD of Jordan, the simulated member country. Like a person profile in AMAN's simulation, a person added here "really exists" for the simulators:

- Add a person: names, date of birth, sex, national number, passport number and expiry, and a personal photo (JPEG or PNG, up to 2 MB). A JOR passport then passes document authenticity at KYC only when its number, names and date of birth match a person on the register and the register shows it valid; any other JOR passport fails. Letter case, spaces, hyphens and apostrophes make no difference, but every given name must be on both sides. The face match stays simulated (the face reference triggers below); the photo is the reference image a real civil ID provider would compare against.
- See why a check failed: "Last identity checks" lists the last 20 checks with the exact detail that differed. "Add this person" fills the form from the traveller's profile. Choosing "All checks pass" on the SimID page decides the chip and the selfie only, not the register.
- Keep your people after a reset: see "Your own register entries" below.
- Upload PKD material: a CSCA certificate (`.cer`, `.crt`, `.pem`, `.der`), a CRL (`.crl`), a CSCA Master List (`.ml`) or an ICAO PKD LDIF download (`.ldif`). Only C=JO CA certificates are kept; a CRL is matched to its CSCA by issuer name. Within a minute every home service imports the new CSCA into its trust store (approved by the pilot seed actors, shown in the government portal under Citizen profiles, Trust store) and takes the newest CRL.
- The records are kept in the simulators' own database (`vnti_simulation` in the stack's PostgreSQL) and survive restarts; `down -v` removes them. The demo travellers who are Jordanian appear as synthetic records.
- The page is on only in the local stack (not on a hosted demo), because it is where real data may be entered.

### Your own register entries (ADR-077)

`docker compose down -v` empties the register. To have your own people back every time:

1. Add the people on http://localhost:5300/registry/jor, with the names exactly as in the passport, and check that the identity check passes.
2. Choose "Save the people added by hand as a seed file" and put the file at `Platform/Cloud/local/civil-register.json`. `Platform/Cloud/local/civil-register.example.json` shows the format with a synthetic person.
3. Run `docker compose -f Platform/Cloud/docker-compose.yml restart simulators`. The page says how many people the file added. A passport number that is already on the register is left as it is: to change a person, remove them on the page first.

The file holds real personal data in plain text. Git and the Docker build ignore it; do not send it to anyone. PKD certificates are not in it: upload them again after a reset.

## PKD certificates (ADR-057)

In a government portal, Citizen profiles, PKD certificates (permission `profiles.pkd-sync`, profile administrators): add a source (`http://simulators/pkd/v1/masterlist.ml` in the development stack), press Pull now, or upload a master list, LDIF, PEM or DER file. What you pull or upload is in use at once; what a scheduled pull finds waits under Trust store until one person puts it in use (ADR-097). A stack created before ADR-057 needs `docker compose up devsetup` (adds `TrustStore__Pkd__AllowedHosts__0=simulators` and `TrustStore__Pkd__AllowHttp=true` to the home env files), `docker compose up migrator` (Home 0013) and a restart of the home containers.

## Documents in RustFS (ADR-058)

Uploaded documents (traveller uploads, case attachments, financial documents) are encrypted by the home or node, then stored in the local RustFS (`rustfs` service, S3 API on http://localhost:9000, console off), one bucket per deployment: `vnti-home-jm`, `vnti-node-jm`, and so on. PostgreSQL keeps the file name, type, size, hash and the object key. The key is in `Platform/Cloud/secrets/rustfs-access-key` and `rustfs-secret-key`. A stack created before ADR-058: run `docker compose up devsetup` (adds the RustFS key and the `ObjectStorage__*` settings), `docker compose up migrator` (Vault 0027, Node 0036), then `docker compose up -d`. Documents uploaded before the switch stay in PostgreSQL and still open.

## Testing a real passport chip on your own machine

The repository and the shared environments hold synthetic data only. A real passport and its country's CSCA stay on your machine: do not commit them, send them to anyone, or paste them into an issue or chat.

For a Jordanian passport (the simulated member country Jordan):

1. On http://localhost:5300/registry/jor, upload Jordan's CSCA certificate and its current CRL (or a master list or LDIF file that holds them), and add yourself as a person with the passport's number, names, date of birth and expiry, and a photo.
2. Wait a minute and check the government portal of Jordan (http://localhost:3017, profile administrator `profiles-admin@jo.vnti.test`), Citizen profiles, Trust store: the CSCA is listed as Active with its CRL.
3. Register at the Jordan traveller portal (http://localhost:3010) or in the app with the Jordan home service (`http://<this computer>:5109`), nationality JOR, and add the passport exactly as on the data page.
4. In the app, Verify identity, Read chip, and hold the passport against the back of the phone until the read finishes. Then take the live selfie ("Real identity check on the phone" above must be set up). The app sends EF.SOD, DG1 and the chip photo (DG2) to its home service, which compares the photo with the live face and does not store it. The profile shows document authenticity from the register and the chip status: Verified when the signature chains to the uploaded CSCA, the CRL is current and DG1 matches the passport entered. On the web portal (no chip reader) the simulators issue a synthetic chip instead, so only the register check is real there.
5. When finished, remove the person and the certificate on the register page, withdraw the anchor in each trust store, or reset the stack (`down -v`) so nothing remains in the local databases.

For a passport of another country:

1. Get the issuing country's CSCA certificate (and its current CRL) from the official source you have, for example that country's ICAO PKD or master list.
2. Government portal of the country you registered with (JM: http://localhost:3001, TT: 3002), Citizen profiles, Trust store: as an administrator, import the CSCA for the issuing country (alpha-3 code), compare the fingerprint and confirm; it is in use at once (ADR-097). Then import the CRL for that anchor. Passive Authentication is inconclusive without a current CRL.
3. Continue as in steps 3 to 5 above, with that home service.

Known limits: Chip Authentication and Active Authentication are not implemented, so a cloned chip is not detected (Passive Authentication proves the data, not the chip); BAC-only and PACE (generic mapping on the standard elliptic curves) chips are supported, PACE integrated or chip authentication mapping are not.

## Reset

To register the same person again you need no reset: sign out in the app, then delete the traveller on http://localhost:5300/test-data (ADR-091).

```bash
docker compose -f Platform/Cloud/docker-compose.yml --profile "*" down -v --remove-orphans   # stops and deletes the databases
```

`--profile "*"` also stops the services that start only with a profile, such as the Face API. Left running, the Face API answers every face check with an error, because it creates the tables of its database only when it starts; its ping page still says OK. `docker compose -f Platform/Cloud/docker-compose.yml --profile kyc restart face-api` repairs that. Restart it also after an update that changes `Platform/Cloud/kyc/setup.sh`: the Face API reads its settings only when it starts. Since 31 December 2026 a face check may take 300 seconds on a busy laptop before the service gives up (120 before).

Keep `Platform/Cloud/secrets/` unless you also delete the databases: new field keys make stored data unreadable. `down -v` also deletes the RustFS volume with the documents (ADR-058). To regenerate everything, run `down -v` and delete `Platform/Cloud/secrets/`.

## Notes

- The portals build with `npm ci` from the committed `Platform/Frontplane/package-lock.json`, so every build uses the same package versions. After changing a dependency, run `npm install` in `Platform/Frontplane` and commit the changed lock file with the `package.json`; `npm ci` fails when the two differ.
- Build caching: portal packages are their own image layer, shared by the three portals and built again only when a `package.json` or the lock file changes. NuGet and npm downloads stay in BuildKit cache mounts. `docker builder prune` empties both; the next build then downloads again.
- `--build` is needed only after a code change. To start the images you already have, leave it out.
- The development secrets are readable by every container user (`chmod a+r`) so the non-root .NET user and PostgreSQL can read them. They are for local use only.
- Running a service outside Docker: the home services, nodes and simulators read the same settings as the env files in `secrets/` (for example `dotnet run --project Platform/Backplane/Vnti.Api.Main` and `Vnti.Api.Integration` with those variables set, plus `dotnet run --project Platform/Business/Vnti.Business.Jamaica`, and host names changed to localhost).

## Member lists, platform fee and country projects (ADR-032)

- Member lists: `curl http://localhost:5201/federation/v1/members` returns node JM's signed list; `/federation/v1/members/status` shows the trusted deployments and any conflict. Each service pulls its peers' lists every five minutes.
- Platform fee: `devsetup` signs a synthetic schedule per country with the development operator root (`secrets/platform-fee-jm.jwt`: 20 JMD, 30 expedited; `platform-fee-tt.jwt`: 15 TTD). The quote shows it as "VNTI service fee". A government portal user with report access gets the signed statement of the operator's share at `/api/countries/JM/reports/settlement/platform-statement`. Stacks started before this change need the reset below (secrets are generated once).
- Country projects: `Platform/Business/Vnti.Business.<Country>` (Jamaica, TrinidadAndTobago, Barbados, Guyana, Bahamas, Haiti, Suriname, Belize, Jordan) register each country's adapters (still the simulators). Point one at another address with `Business__Payment__BaseUrl` (and `Business__Kyc__BaseUrl` and so on) in that country's env file.
