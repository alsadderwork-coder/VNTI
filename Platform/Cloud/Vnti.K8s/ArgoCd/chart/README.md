# VNTI Argo CD chart

As AMAN's `Aman.K8s/ArgoCd/chart`, per site (one country deployment): an AppProject per environment, the
`vnti-<site>-root` app of apps, a platform Application per environment and an infrastructure ApplicationSet per
environment. Install and operating steps: `docs/deployment/kubernetes.md`.

| Object | Name | Deploys |
|---|---|---|
| AppProject | `vnti-<site>-<suffix>` | only to namespace `vnti-<site>-<suffix>` |
| Application | `vnti-<site>-root` | this chart, from the branch |
| Application | `vnti-<site>-platform-<suffix>` | `Helm/Charts/platform` with `values.yaml`, `values-<env>.yaml`, `values-<env>.<site>.yaml` |
| ApplicationSet | `vnti-<site>-infra-<suffix>` | one Application per chart in `charts` with `deploy: true` and `infrastructure.<name>.enabled: true` in `values-<env>.yaml` |

Infrastructure Applications never prune and keep their resources when deleted, so a data volume is never removed by Git.
