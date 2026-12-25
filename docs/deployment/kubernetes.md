# Deploying VNTI on Kubernetes

Status (16 December 2026): the charts are rendered and linted (`helm template`, `helm lint`, `helmfile template`) for the `k8s-local`, `k8s-pilot` and `k8s-azure` environments. They have **not been installed on any cluster yet**. The Hostinger demo keeps running on Docker Compose (docs/deployment/hostinger.md); these charts are for a real cluster (bare metal pilot, Azure AKS, or a local cluster).

The layout follows AMAN's `Aman.K8s` (ADR-045): one Argo CD chart, one platform chart for VNTI's own services, and community charts for the infrastructure, each with `values.yaml`, `values-<env>.yaml` and `values-<env>.<site>.yaml`. A **site** is one country deployment (lower-case alpha-2 code, for example `jm`). Each site gets its own namespace `vnti-<site>-<suffix>` (suffix `local`, `pilot` or `azure`), so no namespace holds two countries' data or keys. In production each country runs its site in its own cluster.

## What is in the repository

| Path | Purpose |
| --- | --- |
| `Platform/Cloud/Vnti.K8s/ArgoCd/chart` | Argo CD per site: AppProject (deploys only to the site's namespace), the `vnti-<site>-root` app of apps, the platform Application and the infrastructure ApplicationSet. Infrastructure Applications never prune, so Git never deletes a data volume. |
| `Platform/Cloud/Vnti.K8s/Helm/Charts/platform` | VNTI's own workloads of one site: Business host (gRPC), home main and integration hosts, node main and integration hosts, traveller and government portals (ADR-052: no operations console), optional simulators, migration job (`Vnti.Admin`), Ingress or Gateway API routes, NetworkPolicies, PodDisruptionBudgets, optional HPA. |
| `Platform/Cloud/Vnti.K8s/Helm/Charts/{postgresql,redis,kafka,kafka-ui,opensearch,rustfs}` | Value files for the community charts the site installs (chart and version are set in `Charts/platform/values-<env>.yaml` under `infrastructure`). |
| `Platform/Cloud/Vnti.K8s/Helm/helmfile.yaml.gotmpl` | The same charts and value files without Argo CD. |
| `Platform/Cloud/Vnti.K8s/scripts/build-local-images.sh` | Builds the three images on the machine for a local cluster. |
| `Platform/Cloud/Vnti.K8s/scripts/local-secrets.sh` | Local cluster only: creates each site's namespace, Secrets and ConfigMaps from synthetic development keys. |

Infrastructure chart sources: PostgreSQL and Redis from `cloudpirates` (OCI on Docker Hub), Kafka from `kubelauncher`, kafka-ui from `provectus`, OpenSearch from `opensearch-project`, RustFS from `charts.rustfs.com`. Each repository URL can be overridden with an environment variable (`VNTI_CHARTS_*` in the helmfile) for a mirror.

## What each infrastructure service does today

| Service | Used by VNTI now | Switch |
| --- | --- | --- |
| PostgreSQL | Yes: every store (`vnti_home_<cc>`, `vnti_vault_<cc>`, `vnti_node_<cc>`) | always on |
| Redis | Yes when on: FusionCache L2 and backplane (ADR-043) | `redis.enabled` |
| Kafka | Yes when on: transport for local outbox messages (MassTransit 8 rider, ADR-043); cross-country traffic stays signed HTTPS | `kafka.enabled` |
| kafka-ui | Operator view of the site's Kafka | `infrastructure.kafka-ui.enabled` |
| OpenSearch | Yes when on: case, authorisation and profile search indices, per country (ADR-045) | `openSearch.enabled` |
| RustFS | Encrypted documents (traveller uploads, case attachments, financial documents), one bucket per deployment (`vnti-home-<cc>`, `vnti-node-<cc>`), ADR-058. The rows in PostgreSQL keep the metadata and the object key | `infrastructure.rustfs.enabled`, `objectStorage.enabled` |

## Install with Argo CD (as AMAN)

1. Create the namespace and its Secrets (next section).
2. Install the Argo CD chart once per site and environment:

```sh
helm upgrade --install vnti-argocd-jm Platform/Cloud/Vnti.K8s/ArgoCd/chart -n argocd --set site=jm
```

`repoURL` and `targetRevision` default to this repository and `trunk`; `environments` lists the environments of the site (default `k8s-pilot`). Use a small values file for anything else, for example an Azure DevOps repository URL after the move.

3. Argo CD then creates the infrastructure Applications and the platform Application from Git. A change to a value file in Git is a deployment.

## Install with helmfile (no Argo CD)

```sh
cd Platform/Cloud/Vnti.K8s/Helm
VNTI_SITES=jm helmfile -e k8s-pilot diff
VNTI_SITES=jm helmfile -e k8s-pilot apply
```

`VNTI_SITES` limits the run to the listed sites; without it every site in the environment's `sites` list is installed. Infrastructure releases come first; the platform release waits for them (`needs`). Migrations are forward-only SQL files in the image, applied by the migration job under a PostgreSQL advisory lock, so two upgrades cannot migrate at once.

## Created out of band (never in values files)

The country's key custodians create these in `vnti-<site>-<suffix>` before the first install:

| Object | Contents |
| --- | --- |
| Secret `vnti-home-env` | `ConnectionStrings__Home`, `ConnectionStrings__Vault`, `Crypto__Vault__KeyId`, `Crypto__Vault__FieldKey`, `Crypto__Vault__LookupKey`, `Business__ApiKey`, `Redis__Password` when Redis is on, `ObjectStorage__AccessKey` and `ObjectStorage__SecretKey` when object storage is on |
| Optional keys for the real identity check (ADR-075, see "Face API" below) | in `vnti-home-env`: `Home__IdentityCapture__ServiceUrl`, `Home__IdentityCapture__Assurance__<n>__Check`, `__Level`, `__Report`; in `vnti-business-env`: `Business__RegulaFace__BaseUrl`, `Business__RegulaFace__MatchThreshold` |
| Secret `vnti-node-env` | `ConnectionStrings__Node`, `Crypto__Node__KeyId`, `Crypto__Node__FieldKey`, `Crypto__Node__LookupKey`, `Business__ApiKey`, `Payments__WebhookSecret`, legal-basis citations (`Node__LegalBasis__*`), `Redis__Password` when Redis is on, `ObjectStorage__AccessKey` and `ObjectStorage__SecretKey` when object storage is on |
| Secret `vnti-business-env` | `Business__ApiKey` and the credentials of the country's outside systems |
| Secret `vnti-home-keys` (files at `/secrets`) | `home-token.pem`, `home-federation.pem`, `home-wallet-provider.pem`, `home-wallet-provider-chain.pem` |
| Secret `vnti-node-keys` (files at `/secrets`) | `node-token.pem`, `node-credential.pem`, `node-federation.pem`, `node-answers-ec.pem`, `platform-fee.jwt` (operator-signed fee schedule, ADR-032) |
| Secret `vnti-postgres-auth` | `postgres-password` (in-cluster PostgreSQL only) |
| Secret `vnti-redis-auth` | `redis-password` (in-cluster Redis only) |
| Secret `vnti-rustfs-auth` | `RUSTFS_ACCESS_KEY`, `RUSTFS_SECRET_KEY` |
| ConfigMap `vnti-trust-bundle` | `trust-bundle.json`, the member directory (public; mounted as a directory so updates reach the pods) |
| ConfigMap `vnti-pinned-roots` (optional) | `pinned-roots.json`, the roots this site accepted out of band |

Keys are RSA 3072 or larger in PKCS#8 PEM (the answer key is EC P-256). Give the migration job a role that may run DDL and the application role DML only where the DBA separates them.

## Azure (AKS)

`values-k8s-azure.yaml` is ready for one country per AKS cluster: application routing add-on (managed NGINX) for ingress, cert-manager cluster issuer `letsencrypt`, Azure CNI overlay pod network, premium managed disks (`managed-csi-premium`) for the in-cluster services, HPA on. To move a site to Azure, copy it to `values-k8s-azure.<site>.yaml`, set the domain, registry (`imageRepository`, for example an ACR) and image tags, and create the Secrets above.

Each in-cluster service can be swapped for a managed one by setting `infrastructure.<name>.enabled: false` and pointing the setting at the service:

| Service | Managed option | What changes |
| --- | --- | --- |
| PostgreSQL | Azure Database for PostgreSQL flexible server | `ConnectionStrings__*` in the env Secrets |
| Redis | Azure Cache for Redis | `redis.connectionString` (with `ssl=true`), access key as `Redis__Password` |
| Kafka | Event Hubs Kafka endpoint | `kafka.bootstrapServers`, `Kafka__SaslUsername` and `Kafka__SaslPassword` in the Secrets |
| OpenSearch | none on Azure; stays in-cluster | none |
| RustFS | stays in-cluster (Azure Blob Storage is not S3-compatible) | none |

Not verified on Azure: these settings follow Microsoft's documented defaults but have not been applied to a subscription.

## Local cluster

For a single-node cluster on a laptop (Rancher Desktop, Docker Desktop, k3d, kind), synthetic data only:

```sh
Platform/Cloud/Vnti.K8s/scripts/build-local-images.sh          # vnti/backplane:local and the two portals
Platform/Cloud/Vnti.K8s/scripts/local-secrets.sh jm,tt,bb      # namespaces vnti-<site>-local + Secrets
cd Platform/Cloud/Vnti.K8s/Helm && helmfile -e k8s-local apply
```

k3d and kind do not see the machine's Docker images: import them (`k3d image import`, `kind load docker-image`). The JM site also runs the simulators. Host names are `<prefix>-<site>.vnti.localhost` over plain HTTP. Sign-ins of the synthetic accounts are written to `./vnti-local-credentials.txt`. Three sites with every infrastructure service need roughly 10 to 12 GB of memory for the cluster; switch off OpenSearch and Kafka in `values-k8s-local.yaml` on a smaller machine.

## Government portal on the internal network only

The government portal is for a country's own staff and is never published on the internet (BR-CORE-04, ADR-063). The chart publishes every service named in `internalIngress.services` (default: `webGovernment`) through a second ingress class, `internalIngress.className` (default `nginx-internal`), or, with Gateway API, through the Gateway `internalIngress.gatewayName`. Each Ingress and HTTPRoute carries the label `vnti.dev/exposure: internal` or `public`, so an admission policy can refuse an internal service on a public class.

Before the first install the country's platform team:

- runs a second ingress controller (or Gateway) whose load balancer has only a private address on the government network, with that class name;
- lets that controller's namespace reach the portal (`networkPolicy.ingressFrom`);
- issues the portal's certificate with DNS-01 or the country's own CA, because HTTP-01 cannot reach a private address;
- optionally narrows callers with `internalIngress.sourceRanges` (NGINX `whitelist-source-range`).

The node API stays public because travellers' wallets fetch credentials from it; its staff endpoints require a staff token and the staff attribute rules (ADR-055). Local clusters set `internalIngress.services: []`. The hosted demo (Docker Compose) keeps the government portal public behind its optional demo gate, because it holds only synthetic data.

## Runtime behaviour that matters for operations

- Replicas: the APIs run two replicas on the pilot. Scheduled jobs take a PostgreSQL advisory lock per pass; the federation outbox claims rows with `FOR UPDATE SKIP LOCKED`.
- Trust bundle: the hosts re-read it every `Federation__TrustBundleReloadSeconds` (default 60). Rotation and revocation need no restart.
- Client addresses: the APIs read `X-Forwarded-For` only from the pod network (`podNetwork`).
- Member lists (ADR-032): every integration host serves `GET /federation/v1/members` and `/status`; each pulls its peers' lists every `Federation__MemberListSyncSeconds` and keeps only entries signed by a root it pinned.
- Access between countries (ADR-047): a message from another country needs a grant. In the government portal, *Integration clients*, each country gives every other member access (permissions and the addresses that member calls from), a second administrator approves it, and the client ID, secret and TOTP key go to the other country by two separate routes. That country enters them under *Access we received*, which also shows whether they work.
  - Upgrading a running network: set `Federation__RequireCountryGrants=false` on every integration host first, exchange the credentials for every pair in both directions, check that each country shows *Working*, then remove the setting. While it is `false`, messages are accepted on their signature alone.
  - The address that counts is the one the integration host sees. Behind a proxy or load balancer set `ForwardedHeaders__TrustedNetworks__0` to the proxy's network, otherwise every caller has the proxy's address. A country needs a fixed outgoing address (NAT gateway) that the others can list.
  - Refusals are in the audit trail as `federation.grant.refused`, with the address and the reason.
- Pods run as non-root with a read-only root filesystem. NetworkPolicy admits traffic only from the same namespace and the ingress controller's namespace.

## Open items

- First install on a real cluster (pilot, AKS or local) and the readiness of each community chart version listed in `values-<env>.yaml`.
- Kafka is plaintext inside the namespace; SASL/TLS for in-cluster Kafka is not configured (Event Hubs uses SASL over TLS).
- OpenSearch runs with its security plugin off in every environment, as AMAN does, reachable only from pods of its namespace (NetworkPolicy). Turn the plugin on with an admin password Secret and TLS before real data.
- RustFS: the service address `rustfs-svc:9000` matches the rustfs chart's template and AMAN's use of chart 0.0.98; not yet installed on a cluster by VNTI. The local secrets script gives the apps the RustFS root key; production should give each home and node a RustFS user limited to its own bucket. Back up the RustFS volume with the databases: documents are no longer in PostgreSQL.
- No Prometheus ServiceMonitor or OpenTelemetry exporter; logs go to standard output.

## Face API of the real identity check (ADR-075)

Not part of the platform chart: each country installs the vendor's Face API ([vendor Helm guide](https://docs.regulaforensics.com/develop/face-sdk/web-service/installation/containers/advanced/helm/)) in its own site, with its own licence, database and object storage. No VNTI chart change is needed; the settings are the optional keys in the Secrets table above.

- The Face API does not authenticate callers. Publish to the internet, over https, only `POST /api/v2/liveness/start`, `POST /api/v2/liveness` and `POST /api/v2/liveness/video`; everything else, and every other method on those paths, answers 404 at the gateway. `Home__IdentityCapture__ServiceUrl` is that public address. Limit the request rate there.
- `Business__RegulaFace__BaseUrl` is the internal address. A NetworkPolicy allows only the gateway and the business pods to reach the Face API.
- In its config: `service.webServer.demoApp.enabled: false`, `service.liveness.consistency: strong` (the default, `eventual`, may not show a capture that was just made).
- VNTI deletes each session when it is judged. Abandoned sessions stay, so set an expiry rule of one day on the `faceapi-sessions` bucket and match `Home__IdentityCapture__RetentionDays`.
- Do not set `Home__IdentityCapture__AcceptSimulatedCaptures` on a real deployment. `Home__IdentityCapture__CompareUnverifiedChips` is for local tests only: with it, a host outside Development refuses to start.
- If the licence server or the licence fails, checks become unavailable; they are never recorded as failed.
