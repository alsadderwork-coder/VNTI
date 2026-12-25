# Hosted demo on a Hostinger VPS

This runbook puts the local demo stack on one internet-facing server so it can be shown from anywhere. It is a **demonstration host**, not a government deployment:

- every provider is a simulator;
- every traveller is synthetic;
- the secrets are demo secrets generated on the server;
- all countries share one machine and one PostgreSQL server.

A government deployment is one cluster per country with keys in the country's own secret store (`kubernetes.md`, `country-onboarding-runbook.md`). Ahmad confirmed demo use on 15 December 2026.

## What Hostinger provides (checked 15 December 2026)

| Fact | Source |
|---|---|
| KVM VPS plans: KVM 1 (1 vCPU, 4 GB RAM, 50 GB NVMe), KVM 2 (2 vCPU, 8 GB, 100 GB), KVM 4 (4 vCPU, 16 GB, 200 GB), KVM 8 (8 vCPU, 32 GB, 400 GB). Root access, one dedicated IP, firewall management, free weekly backups and manual snapshots on every plan. | [Hostinger VPS hosting](https://www.hostinger.com/vps-hosting) |
| The "Docker" OS template is Ubuntu 24.04 with `docker-ce` and `docker-compose` installed; you connect with `ssh root@<vps ip>`. | [How to use the Docker VPS template](https://www.hostinger.com/support/8306612-how-to-use-the-docker-vps-template-at-hostinger/) |
| hPanel also has a Docker Manager that deploys compose files from a URL or pasted YAML. This runbook uses SSH instead: the stack builds its images from the repository and generates its secrets on the server. | [Docker Manager](https://www.hostinger.com/support/12040789-hostinger-docker-manager-for-vps-simplify-your-container-deployments/) |
| The DNS zone editor accepts wildcard A records (`*` as the host); the value must be an IPv4 address; the default TTL is 14400 seconds. | [How to manage A records](https://www.hostinger.com/support/4468886-how-to-manage-a-records-at-hostinger/) |

Prices and plan details change. Check the plan page when buying.

## Which plan

Memory was measured on the running stack (idle, a few minutes after start, `docker stats`, 18 December 2026, after each country gained its integration hosts and Business host):

| Countries | Containers | Memory in use |
|---|---|---|
| 9 (the Caribbean eight and Jordan, the default) | 66 | about 5.5 GB |
| 19 (with the ten African countries, `--profile africa`) | 136 | about 13 GB |

Each country adds about 0.55 GB (four .NET hosts of about 120 MB each, a Business host and two portals). The figures of 15 December 2026 (1.2 GB for three countries) predate the split into main, integration and Business hosts and no longer apply.

Building the images on the server also needs memory, CPU and about 7 GB of disk for images and build cache.

**Recommendation: KVM 2** (2 vCPU, 8 GB, 100 GB) for the default nine countries; build the images elsewhere or stop the stack while building, since 5.5 GB in use leaves little room for a build. **KVM 8** (8 vCPU, 32 GB) for all 19 countries: on a 16 GB machine (KVM 4) the 19-country stack left under 0.5 GB free and one smoke check timed out under that pressure before passing on a re-run. KVM 1 (4 GB) is too small for the default set. These sizes are for a demo. They are not a load figure for a government (see `load-test.md`).

## Addresses

There is one domain and one subdomain per country and service. For `VNTI_DOMAIN=vnti-demo.example.com`, the addresses are:

| Service | Address |
|---|---|
| Traveller portal | `https://travel-jm.vnti-demo.example.com` (also `-tt`, `-bb`, ...) |
| Government portal | `https://gov-jm.vnti-demo.example.com` |
| Home service API (mobile app) | `https://home-jm.vnti-demo.example.com` |
| Node API (wallet, federation) | `https://node-jm.vnti-demo.example.com` |
| Simulators (mailbox, payments, card bureau) | `https://sim.vnti-demo.example.com` |

The proxy (Caddy) obtains a Let's Encrypt certificate for each name the first time it is reached. It is the only container with published ports (80 and 443). The services also reach each other's public names through the proxy, inside the server.

## Steps

1. **Buy and set up the VPS.** In hPanel choose the KVM plan and the OS template "Ubuntu 24.04 with Docker", then set the root password or an SSH key.
2. **Firewall.** In hPanel, VPS, Firewall: allow inbound TCP 22, 80 and 443 and UDP 443, then drop the rest. The stack itself publishes nothing else.
3. **DNS.** In the zone of your domain, add an A record. For a subdomain demo such as `vnti-demo.example.com`, use host `*.vnti-demo`; for a whole domain, use host `*`. Point it at the VPS IP. Wait until `dig +short travel-jm.<your domain>` returns that IP.
4. **Get the code.**
   ```sh
   ssh root@<vps ip>
   git clone https://github.com/alsadderwork-coder/VNTI.git /opt/vnti
   cd /opt/vnti/Platform/Cloud
   cp hosted.env.example .env
   nano .env        # VNTI_DOMAIN, VNTI_ACME_EMAIL, VNTI_COUNTRIES
   ```
   Leave `VNTI_DEMO_TRAVELLERS=true` in `.env`: the 12 demo travellers are off on the local stack and the demo needs them (hand-over O56).
5. **Start.** The first build takes a while.
   ```sh
   docker compose -f docker-compose.yml -f docker-compose.hosted.yml up -d --build
   # hosted.env.example runs the nine Caribbean and Jordan countries (VNTI_COUNTRIES and COMPOSE_PROFILES=caribbean-all in .env, ADR-062);
   # with the African ten as well: add their codes to VNTI_COUNTRIES and set COMPOSE_PROFILES=caribbean-all,africa (see Let's Encrypt limits)
   ```
   `devsetup` writes the demo secrets, the env files and the proxy configuration (`secrets/Caddyfile`) for your domain. The `migrator` then creates the databases, and the services start.
6. **Check.** Run the smoke test from the server; it uses the public addresses:
   ```sh
   docker run --rm --network host -v /opt/vnti:/w -w /w \
     -e VNTI_SMOKE_DOMAIN=<your domain> -e VNTI_COUNTRIES=JM,TT,BB,JO node:22 node Platform/Cloud/ops/smoke.mjs
   ```
   It ends with "All checks passed". The first run may wait while certificates are issued. Then open `https://sim.<domain>/seed`: after a few minutes it reads "done: 12 new demo traveller(s)".
7. **Sign in.** The demo accounts are in `secrets/credentials.txt` and `secrets/test-users-*.json`; treat them like passwords. Travellers register themselves, and their codes arrive in the simulator mailbox (`https://sim.<domain>/mailbox`).

## Protect the demo

By default anyone with the address can open the portals. To ask for one shared user name and password on the portals, consoles and simulators:

```sh
cd /opt/vnti/Platform/Cloud
C="docker compose -f docker-compose.yml -f docker-compose.hosted.yml"
HASH=$($C exec -T proxy caddy hash-password --plaintext 'choose-a-long-password')
printf 'basic_auth {\n\tdemo %s\n}\n' "$HASH" > secrets/demo-gate.caddy
$C exec -T proxy caddy reload --config /etc/caddy/Caddyfile
```

- The government portal is public on the demo only. In production it is published on the country's internal network only (BR-CORE-04, see docs/deployment/kubernetes.md).
- The home and node APIs stay open, because the mobile app and the other countries' nodes call them. They enforce their own sign-in.
- Run the smoke test with `-e VNTI_SMOKE_AUTH=demo:<password>`.
- Remove the gate by writing a comment line into `secrets/demo-gate.caddy` and reloading the proxy.
- Write the file in place, as above. An editor that replaces the file needs a `$C restart proxy`.

The sign-in pages list no demo users on a hosted stack. To list them (for a guided demo), set `VNTI_TEST_USERS_DIR=/secrets` in `.env` and run `up -d` again. Anyone past the gate can then sign in as any demo user.

## Backups

- `Platform/Cloud/hosting/backup.sh` dumps every VNTI database, the RustFS documents volume (ADR-058) and the secrets folder into `/var/backups/vnti/<timestamp>`, with checksums, and keeps 7 days. The secrets are needed to read the vault backups.
- Schedule it with `crontab -e`:
  ```
  30 2 * * * /opt/vnti/Platform/Cloud/hosting/backup.sh >> /var/log/vnti-backup.log 2>&1
  ```
- Hostinger's weekly backups and snapshots copy the whole server, but they stay on Hostinger. For an off-site copy, fetch the backup folder, for example with `scp -r root@<vps ip>:/var/backups/vnti .`.
- Restore with `Platform/Cloud/hosting/restore.sh /var/backups/vnti/<timestamp>`. It stops the services, puts back the secrets, databases and documents, and starts them again. The secrets that were in use are kept in `secrets.previous/`.

## Updates and reset

- **Update:** `git pull`, then the same `up -d --build`. Migrations run on start, and secrets and data are kept.
- **Reset to an empty demo:** run `docker compose -f docker-compose.yml -f docker-compose.hosted.yml down -v`, delete the contents of `secrets/` (`rm -rf secrets/*`), then start again. A change of the country set also needs this reset. The default set is four countries (JM, TT, BB and Jordan, ADR-050); on a hosted demo Jordan's civil register and PKD page is off, so no real personal data reaches the server.
- **Logs:** `docker compose -f docker-compose.yml -f docker-compose.hosted.yml logs -f <service>`.

## Mobile app against the hosted demo

In the app's Settings, set the home country's address to `https://home-jm.<domain>` (or `home-tt`). Release builds refuse plain http. The hosted demo is https, so Release builds work.

## Differences from the local stack

- **Environment:** the services run as `Staging`. There are no developer error pages, and the demo seed data is still created.
- **Cookies:** the portals and consoles set Secure cookies.
- **Forwarded headers:** the APIs trust them only from the stack's own network (`172.31.240.0/24`).
- **Database:** PostgreSQL is not published. Reach it with `docker compose exec postgres psql -U vnti`.
- **Let's Encrypt limits:** four names per country plus `sim`: 37 for the default nine, 77 for all 19. Let's Encrypt issues at most 50 new certificates per registered domain every 7 days ([rate limits](https://letsencrypt.org/docs/rate-limits/), checked 18 December 2026), and the proxy takes one certificate per name, so all 19 countries cannot get their certificates in the same week: start with the nine, add the African ten at least 7 days later, or use a wildcard certificate (DNS challenge, not built, O32). The proxy keeps its certificates in the `caddy-data` volume, so keep that volume across updates. `down -v` deletes it, so do not reset often.

## Not covered

- No high availability: one server, one database.
- No MFA, no WAF, no monitoring beyond `docker compose ps` and logs.
- Repository pulls are over the public internet. The repository is public, so nothing secret may be committed. The secrets exist only on the server and in its backups.
