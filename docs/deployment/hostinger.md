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

Memory was measured on the running stack (idle, after start, `docker stats`, 15 December 2026):

| Countries | Containers | Memory in use |
|---|---|---|
| 3 (JM, TT, BB) | 19 | about 1.2 GB |
| 8 (all Caribbean) | 43 | about 2.9 GB |

Building the images on the server also needs memory, CPU and about 7 GB of disk for images and build cache.

**Recommendation: KVM 2** (2 vCPU, 8 GB, 100 GB) for either set. KVM 1 runs three countries (set VNTI_COUNTRIES=JM,TT,BB), but its single vCPU makes the first build slow and leaves little headroom. Choose KVM 4 only if several people will demonstrate at the same time on all eight countries. These sizes are for a demo. They are not a load figure for a government (see `load-test.md`).

## Addresses

There is one domain and one subdomain per country and service. For `VNTI_DOMAIN=vnti-demo.example.com`, the addresses are:

| Service | Address |
|---|---|
| Traveller portal | `https://travel-jm.vnti-demo.example.com` (also `-tt`, `-bb`, ...) |
| Government portal | `https://gov-jm.vnti-demo.example.com` |
| Operations console | `https://ops-jm.vnti-demo.example.com` |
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
5. **Start.** The first build takes a while.
   ```sh
   docker compose -f docker-compose.yml -f docker-compose.hosted.yml up -d --build
   # all nine countries: set VNTI_COUNTRIES=JM,TT,BB,GY,BS,HT,SR,BZ,JO in .env and add --profile caribbean-all
   ```
   `devsetup` writes the demo secrets, the env files and the proxy configuration (`secrets/Caddyfile`) for your domain. The `migrator` then creates the databases, and the services start.
6. **Check.** Run the smoke test from the server; it uses the public addresses:
   ```sh
   docker run --rm --network host -v /opt/vnti:/w -w /w \
     -e VNTI_SMOKE_DOMAIN=<your domain> -e VNTI_COUNTRIES=JM,TT,BB,JO node:22 node Platform/Cloud/ops/smoke.mjs
   ```
   It ends with "All checks passed". The first run may wait while certificates are issued.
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

- The home and node APIs stay open, because the mobile app and the other countries' nodes call them. They enforce their own sign-in.
- Run the smoke test with `-e VNTI_SMOKE_AUTH=demo:<password>`.
- Remove the gate by writing a comment line into `secrets/demo-gate.caddy` and reloading the proxy.
- Write the file in place, as above. An editor that replaces the file needs a `$C restart proxy`.

The sign-in pages list no demo users on a hosted stack. To list them (for a guided demo), set `VNTI_TEST_USERS_DIR=/secrets` in `.env` and run `up -d` again. Anyone past the gate can then sign in as any demo user.

## Backups

- `Platform/Cloud/hosting/backup.sh` dumps every VNTI database and the secrets folder into `/var/backups/vnti/<timestamp>`, with checksums, and keeps 7 days. The secrets are needed to read the vault backups.
- Schedule it with `crontab -e`:
  ```
  30 2 * * * /opt/vnti/Platform/Cloud/hosting/backup.sh >> /var/log/vnti-backup.log 2>&1
  ```
- Hostinger's weekly backups and snapshots copy the whole server, but they stay on Hostinger. For an off-site copy, fetch the backup folder, for example with `scp -r root@<vps ip>:/var/backups/vnti .`.
- Restore with `Platform/Cloud/hosting/restore.sh /var/backups/vnti/<timestamp>`. It stops the services, puts back the secrets and databases, and starts them again. The secrets that were in use are kept in `secrets.previous/`.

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
- **Let's Encrypt limits:** about 16 names for three countries, 21 for four, 46 for nine. The proxy keeps its certificates in the `caddy-data` volume, so keep that volume across updates. `down -v` deletes it, so do not reset often.

## Not covered

- No high availability: one server, one database.
- No MFA, no WAF, no monitoring beyond `docker compose ps` and logs.
- Repository pulls are over the public internet. The repository is public, so nothing secret may be committed. The secrets exist only on the server and in its backups.
