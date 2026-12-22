# ADR-062: A laptop-sized default local stack, and country profiles published until they arrive

Status: Proposed (recommended option on Ahmad's card of 18 December 2026; he can overturn it, see A263)
Date: 18 December 2026
Deciders: Ahmad (product owner and architect)
Amends: ADR-060 (which countries the local stack starts by default)

## Context

On 18 December 2026 (09:20 UTC) Ahmad reported that the traveller home page on his Windows laptop still listed only two member countries after `docker compose down -v` and a fresh start. A minute later Docker Desktop stopped answering ("failed to connect to the backend: timed out dialing Hyper-V socket").

Checked:

- Trunk (PR 1-39) started fresh on a 16 GB, 4 vCPU Linux machine lists all nine default members. The nine-country stack used about 6 GB of container memory.
- The "Choose your nationality" list holds every full member whose node has sent its country profile to the home service (`members.ts` reads the home's `/country-profiles`). A country whose services did not start, or whose node could not publish, is missing.
- WSL 2 gives its virtual machine, and so Docker Desktop, 50% of the PC's memory unless `.wslconfig` sets `memory` (Microsoft Learn, "Advanced settings configuration in WSL"). A 16 GB laptop therefore has about 8 GB for nine countries, Docker itself and the builds.
- Each node published its profile once at start (`CountryProfilePublisher`); a failure was logged and not retried until the next restart or a manual republish.

Not confirmed: which services failed on Ahmad's laptop. Docker was not running when his machine was checked.

## Decision

1. The default local stack is Jamaica, Trinidad and Tobago, Barbados and Jordan (`VNTI_COUNTRIES` default `JM,TT,BB,JO`). Measured 18 December 2026: 33 containers (31 running after setup), about 2.7 GB; the smoke test passed.
2. Guyana, the Bahamas, Haiti, Suriname and Belize start with the compose profile `caribbean-all` and `VNTI_COUNTRIES=JM,TT,BB,GY,BS,HT,SR,BZ,JO` (about 6 GB; give Docker at least 10 GB). The African ten stay on the `africa` profile and need both profiles.
3. The hosted demo keeps nine countries: `hosted.env.example` sets `VNTI_COUNTRIES` and `COMPOSE_PROFILES=caribbean-all`.
4. A node publishes its country profile at start and, if that fails, retries in the background (5 s, doubling, at most every 2 minutes) until it succeeds. The first attempt still runs before the node serves, as before.

## Consequences

- Five demo countries need one extra switch; the seed packs, Business hosts and Helm values are unchanged.
- The smoke test's default list follows the stack (JM, TT, BB, JO).
- The retry closes one way a country can silently miss the list; it does not help when the node's container itself cannot start.

## Amendment, 22 December 2026

Ahmad (09:09 UTC): run only Jordan, TT and JM, "not even in docker". The default `VNTI_COUNTRIES` is now `JM,TT,JO`;
Barbados's services moved to the `caribbean-all` profile with the other Caribbean countries. The hosted overlay keeps
its own list.
