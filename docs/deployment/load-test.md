# Load test

Script: `Platform/Tests/load/pilot.js` (k6). Synthetic data only; never run it against a live deployment.

```sh
cd Platform/Tests/load
docker run --rm --network host -v "$PWD":/load grafana/k6 run /load/pilot.js
# optional: HUB, NODE, SIM, COUNTRY, OFFICER_TOKEN (adds the officer queue scenario)
```

## Scenarios

| Scenario | Rate | Path | What it exercises |
| --- | --- | --- | --- |
| catalogue | 50 iterations/s (100 requests/s) | hub `GET /catalogue`, `GET /carrier-policies` | public reads by portals and carriers |
| carrier | 20/s | simulator `POST /verifier/v1/check`, which signs a client assertion, reuses its access token and calls the node's `verification/check` | carrier boarding checks end to end, including the disclosure notice to the hub |
| statusList | 30/s | node `GET /statuslists/1` | wallets and verifiers refreshing the signed status list |
| queue (optional) | 5 virtual users | node officer case queue | officer reads, with `OFFICER_TOKEN` |

Thresholds: failure rate under 1%; p95 under 300 ms for reads and under 800 ms for carrier checks.

## Result, 14 December 2026

Environment: the local Docker stack on one 4-core, 15 GB machine (PostgreSQL, hub, two nodes, simulators and portals on the same host, one replica each, PostgreSQL defaults), after the walkthrough had added data.

| Scenario | Requests | Failed | p95 |
| --- | --- | --- | --- |
| catalogue | 6,000 | 0 | 3.6 ms |
| carrier | 1,200 | 0 | 9.1 ms |
| statusList | 1,800 | 0 | 5.6 ms |
| all | 9,004 in 60 s (150/s) | 0 | 6.5 ms |

What this shows: the pilot code paths have no obvious contention at these rates on small data. What it does not show: behaviour with production data volumes (status list size grows with authorisations; the case queue with tens of thousands of cases), network latency between countries, PostgreSQL on separate hosts, or peak arrival patterns at an airport. Size replicas and set autoscaling after a run on the target cluster with representative volumes.

Found while preparing it: a carrier client that requested a new access token for every check would hit the token endpoint's rate limit (20 per minute per client address). Real verifier clients must reuse tokens until they expire; the simulated carrier now does.
