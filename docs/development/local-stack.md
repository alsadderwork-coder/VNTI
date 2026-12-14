# Running the VNTI pilot locally

The local stack runs the P0 pilot on one machine with Docker: the Platform Hub, two synthetic National Nodes (destinations SA and AE), simulators for every external provider, the traveller portal, one government portal per destination and the platform operations console. Everything uses synthetic data and development keys generated on first start.

## Requirements

- Docker Desktop (or Docker Engine) with Compose v2.
- About 4 GB of free memory. First build downloads the .NET 10 SDK, Node 22 and PostgreSQL 17 images.

## Start

From the repository root:

```bash
docker compose -f Platform/Cloud/docker-compose.yml up --build -d
```

Start order is handled by the compose file: `devsetup` writes keys, the trust bundle and per-service settings into `Platform/Cloud/secrets/` (git-ignored, kept between runs), PostgreSQL creates one database per store, `migrator` applies the SQL migrations, then the hub, nodes, simulators and web apps start. Each node seeds its sample product, officer accounts and two verifiers, and publishes the product to the hub catalogue.

Sign-in details: `Platform/Cloud/secrets/credentials.txt`. Each destination has an officer and two supervisors, and the platform has two reviewers, so dual-control steps can be tried.

If you started an earlier version of the stack, run the reset below (`down -v` and delete `Platform/Cloud/secrets/`) once: the second supervisor and reviewer accounts are only written when the secrets are generated.

| Address | What |
|---|---|
| http://localhost:3000 | Traveller portal |
| http://localhost:3001 | Government portal, destination SA (every case goes to an officer) |
| http://localhost:3002 | Government portal, destination AE (auto-grant when every finding is satisfied) |
| http://localhost:5400 | Operations console (platform reviewer: duplicate review, data subject requests, audit; platform administrator: staff and trust store) |
| http://localhost:5300 | Simulators: mailbox, payment pages, outage switches, verifier |
| http://localhost:5100, 5201, 5202 | Hub, node SA and node AE APIs |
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

## Reset

```bash
docker compose -f Platform/Cloud/docker-compose.yml down -v   # stops and deletes the databases
```

Keep `Platform/Cloud/secrets/` unless you also delete the databases: new field keys make stored data unreadable. To regenerate everything, run `down -v` and delete `Platform/Cloud/secrets/`.

## Notes

- The portals build with `npm install` because the repository ignores `package-lock.json`; versions follow the ranges in each `package.json`.
- The development secrets are readable by every container user (`chmod a+r`) so the non-root .NET user and PostgreSQL can read them. They are for local use only.
- Running a service outside Docker: the hub, nodes and simulators read the same settings as the env files in `secrets/` (for example `dotnet run --project Platform/Backplane/Vnti.Api.Hub` with those variables set and host names changed to localhost).
