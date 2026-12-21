# Country adapter: worked sample (Jordan screening)

This is how a country replaces a simulator with its own system. The sample is Jordan's watchlist screening. Its contract is **synthetic**: it is not the interface of any real Jordanian system. When a country supplies the real specification, only the files listed below change.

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

Every country project registers the simulator adapters. Jordan's screening is the only adapter that has been replaced.

## The sample, file by file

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

## Demo behaviour

The synthetic service answers like the generic screening simulator, so demo results do not change:
- A surname containing `SANCTION` is a HIT on the UN list.
- A surname containing `WATCH`, or one added through `POST /screening/v1/watchlist`, is a REVIEW on the national list.
- Switching the `screening` outage on reports both lists DOWN.

The service checks only that a key is sent, not its value.

## Replacing another adapter the same way

1. Add the national contract and the adapter class in `Vnti.Business.<Country>`, implementing the port.
2. Register it in `<Country>Integrations.Register` for the right deployment (node or home), with `builder.AddHttpAdapter`. Then integration health is recorded like any other adapter.
3. Put its address under `Business:<Key>:BaseUrl` and its credentials in the Business Secret.
4. Test the mapping and every failure path against a fake handler. Test against a simulator or the provider's sandbox when one exists.
