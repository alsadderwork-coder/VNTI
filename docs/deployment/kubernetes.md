# Deploying VNTI on Kubernetes

Status: buildable and rendered with `helm template` and `helmfile template` (Helm 3.19, Helmfile 1.1.7). Not yet installed on a cluster; the first install on the target bare-metal cluster is an open item.

## What is in the repository

| Path | Purpose |
| --- | --- |
| `Platform/Cloud/Vnti.K8s/Helm/charts/vnti-backplane` | One .NET process (ADR-044): a deployment's main host (`Vnti.Api.Main`) or integration host (`Vnti.Api.Integration`), a country's Business host (`Vnti.Business.<Country>`, gRPC, `probeType: tcp`), operations console (`Vnti.Admin`) or simulators. Includes the migration job, probes, PodDisruptionBudget, NetworkPolicy, optional Ingress and optional backup CronJob. |
| `Platform/Cloud/Vnti.K8s/Helm/charts/vnti-portal` | One SvelteKit portal (traveller portal or one destination's government portal). |
| `Platform/Cloud/Vnti.K8s/Helm/helmfile.yaml.gotmpl` | Releases per member country: the Business host (namespace `vnti-business-<cc>`, no ingress, reachable only from the country's two deployment namespaces), the home service main and integration hosts with its traveller portal and operations console (`vnti-home-<cc>`), and the node main and integration hosts with its government portal (`vnti-node-<cc>`). No central release (ADR-031). Peers and outside systems call only the integration hosts (`homeIntegrationHost`, `nodeIntegrationHost`). |
| `Platform/Cloud/Vnti.K8s/Helm/environments/pilot.yaml` | Pilot values: host names (placeholders), image tags, countries, pod network. |
| `Platform/Cloud/ops/backup.sh`, `restore.sh` | Database backup and restore (see backup-restore.md). |
| `Platform/Backplane/Vnti.Admin` (`trust` command) | Offline signing of trust entries and revocations (see country-onboarding-runbook.md). |

## Sovereignty layout

Each country's node and government portal are released into a namespace of their own (`vnti-node-sa`, `vnti-node-ae`). In production each country runs its own cluster with the same Helmfile and an environment file that lists only that country, plus `hub.enabled: false`. No release gets another country's database connection, keys or trust root. The pilot puts everything in one cluster for convenience only.

## Images

`Platform/Cloud/docker/backplane.Dockerfile` builds one image with every .NET process under `/app/<project>`; the chart chooses the process with `project`. `portal.Dockerfile` builds one image per portal (`--build-arg APP=traveller-portal` or `government-portal`). Push them to the site registry and set `images.*` in the environment file.

## Created out of band (never in values files)

Per release namespace:

| Object | Home service (`vnti-home-<cc>`) | Node (`vnti-node-<cc>`) |
| --- | --- | --- |
| Secret `vnti-business-env` (namespace `vnti-business-<cc>`) | `Business__ApiKey` (random, 32 bytes or more) and the provider credentials of the country's outside systems: one Secret per country, serving both columns | (same Secret) |
| Secret `vnti-home-env` / `vnti-node-env` (environment variables) | `Business__ApiKey` (the country's Business key), `ConnectionStrings__Home`, `ConnectionStrings__Vault`, `Crypto__Vault__KeyId`, `Crypto__Vault__FieldKey`, `Crypto__Vault__LookupKey` | `ConnectionStrings__Node`, `Crypto__Node__KeyId`, `Crypto__Node__FieldKey`, `Crypto__Node__LookupKey`, `Business__ApiKey`, `Payments__WebhookSecret` |
| Secret `vnti-home-keys` / `vnti-node-keys` (files, mounted at `/secrets`) | `home-token.pem`, `home-federation.pem`, `home-wallet-provider.pem`, `home-wallet-provider-chain.pem` | `node-token.pem`, `node-credential.pem`, `node-federation.pem`, `platform-fee.jwt` (the operator-signed platform fee schedule for the country, ADR-032; signed with `Vnti.Admin trust sign-platform-fee`) |
| ConfigMap `vnti-trust-bundle` (public, mounted at `/trust`, the member directory, each entry signed by its country's root) | `trust-bundle.json` | `trust-bundle.json` |
| ConfigMap `vnti-pinned-roots` (public, mounted at `/pinned`, owned by this deployment) | `pinned-roots.json`: the roots this deployment accepted out of band (member countries, and on nodes the operator root that signs the fee schedule) | same |
| TLS secrets for the ingress hosts | `vnti-home-tls`, `vnti-home-integration-tls`, `vnti-traveller-portal-tls`, `vnti-ops-console-tls` | `vnti-node-tls`, `vnti-node-integration-tls`, `vnti-government-portal-tls` |

Keys are RSA 3072 or larger in PKCS#8 PEM. The migration job uses the same connection string keys; give it a role that may run DDL and give the application role DML only where the site's DBA separates them (set `migration.connectionSecretKeys` to other keys).

PostgreSQL is not part of the charts. Use the site's managed PostgreSQL 17 (or an operator) with one database per store: `vnti_home_<cc>`, `vnti_vault_<cc>` and `vnti_node_<cc>`, all in the country's own cluster.

## Install

```sh
cd Platform/Cloud/Vnti.K8s/Helm
helmfile -e pilot diff
helmfile -e pilot apply
```

`helmDefaults` sets `atomic: true` and `wait: true`: a release whose migration job or rollout fails is rolled back. Migrations are forward-only SQL files embedded in the image, applied by the pre-install and pre-upgrade hook under a PostgreSQL advisory lock, so two upgrades cannot migrate at once.

## Runtime behaviour that matters for operations

- Replicas: home services and nodes run two replicas by default. Scheduled jobs (expiry, re-screening, reconciliation, retention) take a PostgreSQL advisory lock per pass, so only one replica runs each pass. The federation outbox claims rows with `FOR UPDATE SKIP LOCKED`. Verifier assertion ids are recorded in the node database.
- Country programme and legal basis (ADR-028, ADR-033): each `countries` entry in the environment values sets `participation` (`full` or `lanesOnly`) and `laneRecognition` (member codes whose lane credentials this country's lanes accept). The legal-basis register (`Node__LegalBasis__Enrolment`, `__Retention`, `__CrossBorderTransfer`, and `__Exchange__<CC>` for every other member) is not in the values: put counsel's citations in the `vnti-node-env` secret. Without them the node refuses to publish products and refuses travellers from members with no exchange entry.
- The operations console runs one replica: its antiforgery keys are per pod.
- Trust bundle: the ConfigMap is mounted as a directory (not `subPath`) so an update reaches the pods; the hosts re-read the file every `Federation__TrustBundleReloadSeconds` (default 60). Rotation and revocation need no restart.
- Client addresses: the APIs read `X-Forwarded-For` only from `ForwardedHeaders__TrustedNetworks__N` (set to the pod network). Portals read the browser's address from the ingress (`ADDRESS_HEADER`, `XFF_DEPTH`) and pass it on sign-in, so the sign-in rate limit applies per client.
- Federation peers: `Federation__Peers__node_<CC>` (underscore form, valid as an environment variable everywhere) on home services; `Federation__Peers__home_<CC>` for every member's home service on nodes.
- Optional federation mTLS: set `Federation__Mtls__ClientCertificatePath`, `ClientKeyPath` for outbound and `Federation__Mtls__Required=true` with `CaBundlePath` for inbound. Inbound needs TLS terminated in the pod; when the ingress or a service mesh terminates TLS, enforce mTLS there and leave `Required` off. Envelope signatures remain the primary control either way.
- Pods run as non-root with a read-only root filesystem; `/tmp` is an `emptyDir` and `HOME=/tmp`.
- NetworkPolicy admits traffic to the pods only from the same namespace and the namespaces in `ingressNamespaceSelector`. Egress is open (peers, providers, database); restrict it at the site's firewall.

## Not covered yet

- No HorizontalPodAutoscaler: size from the load test (docs/deployment/load-test.md) first.
- No Prometheus ServiceMonitor or OpenTelemetry exporter configuration; logs go to standard output.
- The simulators are not part of the Helmfile. A real deployment configures provider adapters (FR-INT-003) instead.

## Member lists and country integrations (ADR-032)

- Every node and home service serves `GET /federation/v1/members` (the entries and revocations it trusts, signed with its federation key) and `GET /federation/v1/members/status` (trusted deployments and conflicts). Both are public data. Each pulls the lists of its `Federation__Peers__*` every `Federation__MemberListSyncSeconds` (default 300; 0 turns it off) and keeps only entries signed by a root in its own pinned-roots file. Adding a member: pin its root after confirming the fingerprint with that country.
- Country integrations: the image contains every `Platform/Business/Vnti.Business.<CC>` project; the deployment's `Deployment__CountryCode` selects its own. Settings of a country's adapters go under `Business__<Integration>__BaseUrl` (for example `Business__Payment__BaseUrl`, `Business__Payment__MerchantId`); credentials come from the country's secret store.
