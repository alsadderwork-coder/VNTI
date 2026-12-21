# Country adapters: worked samples (screening in Jordan, Jamaica, Trinidad and Tobago)

This is how a country replaces a simulator with its own system. There are three samples, all for watchlist screening: Jordan, Jamaica, and Trinidad and Tobago.

Their contracts are **synthetic**: none is the interface of a real Jordanian, Jamaican or Trinidadian system. The three are shaped differently on purpose, to show that the adapter absorbs the difference and the node does not change. When a country supplies the real specification, only that country's files change.

## Where the country part lives

The built-in activities run the same code in every country's node. What differs per country is the outside system an activity calls. That call goes through a provider port (`Vnti.Core/Services/Providers/ProviderPorts.cs`), served by the country's Business host `Platform/Business/Vnti.Business.<Country>` (ADR-044).

| Built-in activity | Port | Registered for |
|---|---|---|
| Screening | `IScreeningProvider` | Node |
| SLTD | `ISltdProvider` | Node |
| Payment | `IPaymentProvider` | Node |
| Destination identity | `IIdentitySessionProvider` | Node |
| Card issuance | `ICardPrintProvider` | Home |

Chip verification, identity evidence, financial evidence, risk assessment, consult issuer and request information call no country system.

Every country project registers the simulator adapters. Screening in JO, JM and TT is the only adapter that has been replaced.

## The three samples

| | Jordan | Jamaica | Trinidad and Tobago |
|---|---|---|---|
| Project folder | `Vnti.Business.Jordan/Screening` | `Vnti.Business.Jamaica/Screening` | `Vnti.Business.TrinidadAndTobago/Screening` |
| Simulated endpoint | `POST /jor/watchlist/v2/inquiries` | `POST /jam/screening/v1/person-checks` | `POST /tto/watchlist/api/search` |
| Credential (settings) | `X-Api-Key` (`Business:Screening:ApiKey`) | Bearer token (`Business:Screening:Token`) | `X-Client-Id` and `X-Client-Secret` (`Business:Screening:ClientId`, `ClientSecret`) |
| Date of birth | dd/MM/yyyy | ISO yyyy-MM-dd | yyyyMMdd |
| Lists that must be searched | UN, NATIONAL (`Business:Screening:Lists`) | UN-SANCTIONS, JCF-WATCHLIST | UNSC, TTPS-WL |
| Confirmed / for review | HIT / REVIEW, score 0 to 100 | STRONG / WEAK, similarity 0 to 1 | EXACT / PARTIAL, percent |
| VNTI source names | `jo-watchlist/<list>` | `jm-screening/<source>` | `tt-watchlist/<list>` |

Jamaica also returns one overall outcome. ERROR is Unavailable. A MATCH or POSSIBLE_MATCH with no match listed goes to an officer as a possible match.

## Jordan's sample, file by file (the others follow the same layout)

| File | What it does |
|---|---|
| `Vnti.Business.Jordan/Screening/JordanWatchlistContract.cs` | The national system's own request and answer (synthetic). |
| `Vnti.Business.Jordan/Screening/JordanWatchlistScreeningProvider.cs` | Maps the VNTI request to the service, calls it, and maps the answer back. |
| `Vnti.Business.Jordan/JordanIntegrations.cs` | Registers the adapter for JO's node in place of the simulator. |
| `Vnti.Simulation.Api/JordanWatchlist.cs` | The synthetic service, `POST /jor/watchlist/v2/inquiries`, so the stack runs without Jordan. |
| `Vnti.UnitTests/Business/JordanWatchlistScreeningTests.cs` | Mapping, errors and registration, against a fake HTTP handler. |
| `Vnti.IntegrationTests/EndToEnd/JordanWatchlistTests.cs` | The adapter against the simulated service. |

## What every adapter must do

1. **Map the request.** VNTI sends `ScreeningRequest(SubjectRef, GivenNames, Surname, DateOfBirth, Nationality)`. The sample turns it into `inquiry_ref`, `first_name_latin`, `family_name_latin`, `birth_date` (dd/MM/yyyy), `nationality` and the lists to search.
2. **Authenticate from configuration.** The credential is `Business:Screening:ApiKey`, sent as `X-Api-Key`. Locally DevSetup writes a random value into `business-jo.env`. In Kubernetes it belongs in the Business Secret (`vnti-business-env`, key `Business__Screening__ApiKey`). It is never committed. Without it the adapter does not call the service.
3. **Map the answer.**
   - Each list becomes a source named `jo-watchlist/<LIST>`, with its edition as the list version (FR-SEC-004).
   - `HIT` becomes a match. `REVIEW` becomes a possible match.
   - Any other decision becomes a possible match for an officer, never dropped and never a match.
   - The score from 0 to 100 becomes a confidence from 0 to 1.
4. **Fail safe.** The check is Unavailable, never Clear (FR-SEC-008), when any of these happens:
   - a refusal (401/403/400/429/5xx);
   - a timeout or failed connection;
   - a body that is not valid JSON;
   - an answer for another inquiry;
   - a list that was asked for but was down or not reported.

   Logs carry the inquiry reference and the HTTP status, never names or dates of birth.

## Settings (JO Business host)

| Setting | Meaning | Default |
|---|---|---|
| `Business:Screening:BaseUrl` | The service's address | The simulators |
| `Business:Screening:ApiKey` | Credential (secret store) | none: screening Unavailable |
| `Business:Screening:Lists` | Lists to search, comma separated | `UN,NATIONAL` |

## Demo behaviour: the Checks page

The simulated services answer from the **Checks page**, http://localhost:5300/checks, which has one tab per simulated country. Entries are kept in the simulators' database (`vnti_simulation`), so they survive a restart.

| What | Scope | Effect |
|---|---|---|
| National watchlist entry | One country | Hits only in that country, as Match or Review |
| UN sanctions entry | Shared | Hits in every country |
| Stolen or lost document | Shared, like INTERPOL's SLTD | Every country's SLTD check finds it; the issuing country must match |
| Screening or SLTD switch | One country | That country's check is Unavailable and goes to an officer; the others carry on |
| Query log | One country | Time, service, surname or masked document number, result, reference |

An entry matches on surname. Given names and date of birth also have to match when the entry has them; a blank one matches anyone. The same lists also feed the generic screening and SLTD simulators that the other countries use.

How a simulated service knows who asks: every adapter whose address is the simulators sends `X-Vnti-Country: <alpha-2>`. A real system is never sent this header.

The old shortcuts still work in every country:
- A surname containing `SANCTION` is a match on the UN list.
- A surname containing `WATCH`, or one added through `POST /screening/v1/watchlist`, is a possible match on the national list.
- A document number starting with `LOST` is reported stolen.
- The Outages page switches a service off for every country.

A JSON API does the same as the page, for scripts:
- `POST /checks/v1/watchlist` and `POST /checks/v1/stolen-documents`
- `GET` on the same two paths, and `DELETE /checks/v1/.../{id}`
- `GET /checks/v1/log?country=JM`
- `POST /checks/v1/{country}/{screening|sltd}/toggle`

The simulated services check only that a credential is sent, not its value.

## Replacing another adapter the same way

1. Add the national contract and the adapter class in `Vnti.Business.<Country>`, implementing the port.
2. Register it in `<Country>Integrations.Register` for the right deployment (node or home), with `builder.AddHttpAdapter`. Then integration health is recorded like any other adapter.
3. Put its address under `Business:<Key>:BaseUrl` and its credentials in the Business Secret.
4. Test the mapping and every failure path against a fake handler. Test against a simulator or the provider's sandbox when one exists.
