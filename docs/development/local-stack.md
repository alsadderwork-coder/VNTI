# Running the VNTI pilot locally

The local stack runs the P0 pilot on one machine with Docker: two synthetic member countries, SA and AE, each with a traveller home service (its own databases, traveller portal and operations console) and a National Node (ADR-031, no central Hub), simulators for every external provider, the traveller portal, one government portal per destination and the platform operations console. Everything uses synthetic data and development keys generated on first start.

## Requirements

- Docker Desktop (or Docker Engine) with Compose v2.
- About 4 GB of free memory. First build downloads the .NET 10 SDK, Node 22 and PostgreSQL 17 images.

## Start

From the repository root:

```bash
docker compose -f Platform/Cloud/docker-compose.yml up --build -d
```

Start order is handled by the compose file: `devsetup` writes keys, the trust bundle and per-service settings into `Platform/Cloud/secrets/` (git-ignored, kept between runs), PostgreSQL creates one database per store, `migrator` applies the SQL migrations, then the hub, nodes, simulators and web apps start. Each node seeds its sample product, officer accounts and two verifiers, and publishes the product to the hub catalogue.

Sign-in details: `Platform/Cloud/secrets/credentials.txt`, and on each sign-in page under "Test users" (development only, ADR-029): choose one to fill the form. Each destination has an officer and two supervisors, and the platform has two reviewers, so dual-control steps can be tried.

Demo data: about four minutes after start the simulators have created 12 demo travellers (demo01@travellers.vnti.test to demo12@travellers.vnti.test) with applications to SA, AE or both; most are paid, the SA officer has granted three and refused one, and the rest wait in the queues (one with a possible watchlist match). Progress and a re-run button: http://localhost:5300/seed. Turn it off with `Simulator__Seed__Enabled=false` in `secrets/simulators.env`.

If you started an earlier version of the stack, run the reset below (`down -v` and delete `Platform/Cloud/secrets/`) once: the second supervisor and reviewer accounts are only written when the secrets are generated.

| Address | What |
|---|---|
| http://localhost:3000 | Traveller portal of the SA home service (SAU nationals, and non-member nationals who last visited SA) |
| http://localhost:3003 | Traveller portal of the AE home service (ARE nationals, and non-member nationals who last visited AE) |
| http://localhost:3001 | Government portal, destination SA (every case goes to an officer) |
| http://localhost:3002 | Government portal, destination AE (auto-grant when every finding is satisfied) |
| http://localhost:5400, 5401 | Operations consoles of the SA and AE home services (reviewer: possible duplicates, data subject requests, audit; administrator: staff and trust store). Accounts `reviewer@home-sa.vnti.test` and so on, listed on the sign-in page |
| http://localhost:5300 | Simulators: mailbox, payment pages, outage switches, verifier |
| http://localhost:5101, 5102 | Home service APIs, SA and AE (ADR-031: there is no Hub) |
| http://localhost:5201, 5202 | Node SA and node AE APIs |
| localhost:5433 | PostgreSQL (user `vnti`, password in `secrets/postgres-password`) |

## Walkthrough

1. Traveller portal: create an account. The 6-digit code arrives in the simulator mailbox (http://localhost:5300/mailbox).
2. Profile: enter personal details (3-letter nationality code, for example JOR), add a passport (3-letter issuing state, any number), then verify identity with any face token. The profile becomes Active.
3. Apply: choose both destinations, answer the questions, give consent and submit. Each destination creates its own application and sends a quote.
4. Applications: pay each one on the simulated checkout page. AE grants automatically when every rule is satisfied; SA goes to an officer.
5. Government portal SA: sign in as the SA officer, open the case under Under Review, claim it, then grant, refuse or request information. The traveller sees the result and the signed credential.
6. Verification: on http://localhost:5300/verifier choose a carrier or border verifier and enter the passport number and issuing state. Carriers get valid or not valid; border verifiers also get the authorisation number, product and holder name.
7. Supervisor pages (sign in as a supervisor): dashboard with CSV export for a period, revoke, suspend or reinstate authorisations, create product versions and submit them for publication (the other supervisor approves), register verifiers, check the audit chain.
8. Reconsideration: refuse an SA case as the officer. The traveller asks for reconsideration from Applications; a supervisor (not the officer who refused) claims and decides it.
9. Cross-country request: in the AE portal open any AE application and use "Ask another participating country" with country SA. In the SA portal a supervisor opens Country requests, chooses which scopes to release and records the decision. The AE case then shows the released data with a verified signature.
10. Your data (traveller portal): download the JSON export or ask for a correction, restriction or deletion. A platform reviewer decides it in the operations console under Data requests. "Who received your data" lists each destination application, released cross-country answers and each carrier or border check (AE's sample configuration withholds nothing; set `Disclosure__Withhold__border` on a node to try withholding).
11. Arabic: use the language link in either portal's header. Both portals are fully translated, right to left; the traveller's choice also sets the language of their notifications.
12. Wallet: a granted application shows "Add to a wallet" with an `openid-credential-offer://` link. The issuer metadata is at http://localhost:5202/.well-known/openid-credential-issuer and the status list at http://localhost:5202/statuslists/1. `Platform/Tests/Vnti.IntegrationTests/EndToEnd/WalletAppFlowTests.cs` runs the mobile wallet's code against a node. To try the app on an Android device or emulator: build it with `scripts/build-mobile.sh` (needs the `maui-android` workload and the Android SDK), set `Node__PublicBaseUrl=http://<your computer's LAN address>:5202` in `node-ae.env` so the offer names an address the phone and the other containers can both reach, restart `node-ae`, and deploy a Debug build (`dotnet build -t:Run -f net10.0-android` in `Platform/Mobile/Vnti.Wallet.App`). Open the offer link on the phone, or paste it into the app; Debug builds accept plain http, Release builds refuse it.
13. Policy simulation: on a supervisor's Products page, Simulate runs synthetic cases against that version and the published one and marks what changed.
14. Staff: sign in as the country administrator (admin@sa.vnti.test) to invite, change roles of, deactivate and unlock officer accounts; invitations arrive in the simulator mailbox. In the operations console, platform administrators manage platform staff and the CSCA trust store.
15. Movements: AE and SA officers see border feed discrepancies under Movements; post synthetic crossings to the simulator (`POST http://localhost:5300/border/v1/{country}/crossings`, described on the simulator home page), which signs and forwards them to the node.
16. Notification templates: a supervisor opens Notifications in the government portal and saves a template for an event and language; the next status change of that event uses it (simulator mailbox).
17. Refunds and disputes: on a paid case a supervisor requests a full or partial refund with a reason; the simulator confirms it by webhook a moment later. `POST http://localhost:5300/payments/v1/checkouts/{id}/dispute?outcome=opened|won|lost` raises a dispute.
18. Decision targets and carrier service level: products show their standard and expedited targets; the applications list shows each case's due time and the dashboard counts decisions within target. The Verifiers page sets the carrier availability target and fallback; switch "carrier-link" off on the outages page to see a carrier check return the fallback from the hub.
19. Wallet presentation (OpenID4VP): `POST /api/countries/{CC}/presentations` with a verifier token returns an `openid4vp://` request for a QR code; `PresentationTests.cs` shows a test wallet answering it.
20. Load test: `Platform/Tests/load/pilot.js` (k6), see `docs/deployment/load-test.md`.
21. APEC-style features (ADR-028). Home attestation: a traveller with nationality ARE and an ARE passport asks for one under Profile; an AE supervisor issues it under Home attestations; an application to SA (which accepts attestations) then carries it, and SA's case shows it. Card: Card in the traveller portal (printable) or the Card tab in the app. Apply offers "Select all destinations" and a priority box per destination. Employer: add it under Profile before applying to SA, change it after a grant, and the SA case shows an employer-change review. Renew and "Lost or replaced phone?" are on Applications. Lanes-only: set `Node__Programme__Participation=lanesOnly` in a node's env file and restart it; the hub then lists that country as lanes only and refuses applications to it. The expiry reminder goes out from the hub job (`Jobs__IntervalSeconds`) 90 days before expiry.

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
| Same face token on two profiles | Duplicate review in the operations console |
| http://localhost:5300/outages | Take a provider down: its checks become Unavailable, never clear |

## Android app on a phone

The traveller app (`Platform/Mobile/Vnti.Wallet.App`, ADR-027) runs against this stack. CI only compiles it; it has not been run on a device yet (hand-over O5).

1. Find this computer's address on the Wi-Fi network the phone uses (for example `192.168.1.20`). The phone must reach ports 3000, 3003, 5101, 5102, 5201, 5202 and 5300 on it; allow them in the computer's firewall.
2. Start the stack with that address so issuer URLs, the wallet sign-in page and payment pages point at it. The address is written only when the secrets are generated, so on an existing stack reset first (see Reset, including deleting `Platform/Cloud/secrets/`):

   ```bash
   VNTI_PUBLIC_HOST=192.168.1.20 docker compose -f Platform/Cloud/docker-compose.yml up --build -d
   ```

   (PowerShell: `$env:VNTI_PUBLIC_HOST="192.168.1.20"` first.) The containers call the nodes' public addresses for payment webhooks, so Docker must be able to reach that address too, which it normally can.
3. Build and install the app with the phone connected by USB and developer mode on: from Visual Studio (Android target), or `dotnet build Platform/Mobile/Vnti.Wallet.App -t:Run -f net10.0-android` with the `maui-android` workload and the Android SDK installed.
4. In the app, open Settings, choose the home country (SA or AE) and set its address to `http://192.168.1.20:5101` for SA or `:5102` for AE, save and restart the app. The defaults (`http://10.0.2.2:5101` and `:5102`) are the Android emulator's address for this computer. A traveller whose nationality is neither SAU nor ARE ticks "the latest member country I visited" on the profile; a SAU national cannot register at the AE home, and the reverse.
5. Register or sign in, add a passport, verify identity (chip and selfie through the KYC simulator), apply, pay in the browser, and add the granted authorisation to the wallet. Verification e-mails and wallet codes arrive in the simulator mailbox (port 5300).

Local settings differ from deployments on purpose: the home services accept software holder keys and devices with an unlocked bootloader, and nodes accept any key storage level. The Android emulator's key attestation is not expected to chain to Google's roots, so use a phone for anything beyond the screens.

## Testing a real passport chip on your own machine

The repository and the shared environments hold synthetic data only. A real passport and its country's CSCA stay on your machine: do not commit them, send them to anyone, or paste them into an issue or chat.

1. Get the issuing country's CSCA certificate (and its current CRL) from the official source you have, for example that country's ICAO PKD or master list.
2. Operations console of the home service you registered with (SA: http://localhost:5400, AE: 5401), Trust store: as an administrator, import the CSCA for the issuing country (alpha-3 code, for example `JOR`); sign in as the second administrator to approve it (dual control). Then import the CRL for that anchor. Passive Authentication fails closed without a current CRL.
3. In the app, add the passport with the same document number, date of birth and expiry as the data page (scan the MRZ or type it), then Verify identity, Read chip, and hold the passport against the back of the phone until the read finishes.
4. The app sends only EF.SOD and DG1 to its home service; the face image (DG2) stays on the phone. The profile shows the chip status: Verified when the signature chains to the imported CSCA, the CRL is current and DG1 matches the passport entered.
5. When finished, withdraw the anchor in the trust store and reset the stack if the passport's data should not remain in the local databases.

Known limits: Chip Authentication and Active Authentication are not implemented, so a cloned chip is not detected (Passive Authentication proves the data, not the chip); BAC-only and PACE (generic mapping on the standard elliptic curves) chips are supported, PACE integrated or chip authentication mapping are not.

## Reset

```bash
docker compose -f Platform/Cloud/docker-compose.yml down -v   # stops and deletes the databases
```

Keep `Platform/Cloud/secrets/` unless you also delete the databases: new field keys make stored data unreadable. To regenerate everything, run `down -v` and delete `Platform/Cloud/secrets/`.

## Notes

- The portals build with `npm install` because the repository ignores `package-lock.json`; versions follow the ranges in each `package.json`.
- The development secrets are readable by every container user (`chmod a+r`) so the non-root .NET user and PostgreSQL can read them. They are for local use only.
- Running a service outside Docker: the hub, nodes and simulators read the same settings as the env files in `secrets/` (for example `dotnet run --project Platform/Backplane/Vnti.Api.Hub` with those variables set and host names changed to localhost).

## Member lists, platform fee and country projects (ADR-032)

- Member lists: `curl http://localhost:5201/federation/v1/members` returns node SA's signed list; `/federation/v1/members/status` shows the trusted deployments and any conflict. Each service pulls its peers' lists every five minutes.
- Platform fee: `devsetup` signs a synthetic schedule per country with the development operator root (`secrets/platform-fee-sa.jwt`: 20 SAR, 30 expedited; `platform-fee-ae.jwt`: 15 AED). The quote shows it as "VNTI service fee". A government portal user with report access gets the signed statement of the operator's share at `/api/countries/SA/reports/settlement/platform-statement`. Stacks started before this change need the reset below (secrets are generated once).
- Country projects: `Platform/Business/Vnti.Business.SA` and `Vnti.Business.AE` register each country's adapters (still the simulators). Point one at another address with `Business__Payment__BaseUrl` (and `Business__Kyc__BaseUrl` and so on) in that country's env file.
