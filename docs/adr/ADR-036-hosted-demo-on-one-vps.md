# ADR-036: Hosted demo on one VPS behind a TLS reverse proxy

Status: Accepted for implementation (15 December 2026). Ahmad, 13:36 UTC: "please note i will host this on hostinger, so prepare it to be hosted there"; 13:39 UTC: "yes i know i will just use it as a demo". The product choice (VPS with Docker) and the details below are assumptions A96 to A100.
Date: 15 December 2026

## Context

The local stack (docker compose) publishes one port per service on localhost and runs as Development. Ahmad wants the demo on Hostinger. Hostinger's shared web hosting cannot run .NET services or PostgreSQL. Its KVM VPS plans give root access, a dedicated IPv4 address and an Ubuntu 24.04 template with Docker and Compose installed [V, deployment/hostinger.md]. The Kubernetes path (ADR-015 dedicated national instances; Helm charts in `deployment/kubernetes.md`) targets one cluster per country and is more than a single demo server needs.

## Decision

1. **One VPS runs the compose stack with an overlay**, `Platform/Cloud/docker-compose.hosted.yml`. Only a Caddy reverse proxy publishes ports (80 and 443). Every other port mapping is reset.
2. **One domain, one subdomain per country and service.** The subdomains are `travel-`, `gov-`, `ops-`, `home-` and `node-<cc>`, plus `sim`, all under `VNTI_DOMAIN`. One wildcard DNS record covers them. Caddy obtains a certificate per name from Let's Encrypt.
3. **`Vnti.DevSetup --public-domain=<domain>`** writes three things:
   - every public URL as https on those names (issuer URLs, federation addresses, wallet sign-in, payment returns, simulator pages);
   - the Caddyfile;
   - an empty `demo-gate.caddy`.

   The services run as `Staging`, so there are no developer error pages and the demo seed still runs. The APIs trust forwarded headers only from the stack's fixed network `172.31.240.0/24`.
4. **The services reach each other's public names through the proxy, inside the server** (network aliases on the proxy). Federation and issuer URLs are the same as a browser sees.
5. **Optional demo gate**: one shared basic-auth login on the portals, consoles and simulators. The home and node APIs stay open because the mobile app and other nodes call them, and they enforce their own authentication. Demo users are not listed on sign-in pages unless `VNTI_TEST_USERS_DIR` is set. The portals and consoles set Secure cookies.
6. **Backups**: `hosting/backup.sh` dumps every VNTI database plus the secrets folder (needed to read vault backups), keeps 7 days and runs by cron. `hosting/restore.sh` restores one backup folder. Hostinger's weekly backups and snapshots are extra, not off-site.

## Consequences

- It is a demo, not a deployment model. All countries share one machine, one database server and secrets generated on that machine. Government deployments stay on the per-country Kubernetes path.
- Measured idle memory: about 1.2 GB for three countries and 2.9 GB for eight. KVM 2 (8 GB) is recommended for either.
- Verified locally with `VNTI_DOMAIN=vnti.localhost` and Caddy's local CA trusted in the containers: the smoke test passes end to end through the proxy, with and without the gate; browser sign-in works with Secure cookies; backup then restore then smoke test passes. A real domain and Let's Encrypt were not exercised here.
- The smoke test takes `VNTI_SMOKE_DOMAIN` and `VNTI_SMOKE_AUTH`, so it runs against the hosted demo.

## Alternatives considered

- **Hostinger Docker Manager with a compose file from the repository URL**: it cannot generate the per-domain secrets and proxy configuration before start. SSH plus the overlay keeps one procedure.
- **Published ports without a proxy**: no TLS, many open ports, and the mobile app's Release builds refuse http.
- **Kubernetes (k3s) on the VPS with the Helm charts**: closer to production but heavier on one small server, and the charts expect per-country secret stores.
