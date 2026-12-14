# VNTI Claude Code Cloud Development Environment

Document: VNTI Milestone 0 (SRS 18.3)
Date: 14 December 2026
Status: Draft for approval
Related: ADR-017

## 1. What was verified in this session (14 December 2026)

| Item | Finding | Classification |
|---|---|---|
| GitHub identity in the cloud container | `gh api user` returns `alsadderwork-coder` | Verified |
| Repositories available to attach | One unrelated private repository was available. No VNTI repository exists or is attached | Verified |
| Repository attached to this session | None | Verified |
| VNTI files | Only `/mnt/project-files/VNTI/CLAUDE.md` and `docs/VNTI-SRS-001.md` existed before this assessment; the project shared folder is not a Git repository | Verified |
| AMAN location | Azure DevOps, not GitHub. Reached only through a read-only-by-conduct device folder on the user's workstation | Verified |
| AMAN write protection | The device bridge did not report whether the folder connection is read-only. Read-only was maintained procedurally (only read commands were run); it was not tested by attempting a write | Verified limitation |
| AMAN git operations through the bridge | `git status` timed out at 120 s on the Windows mount | Verified |

Conclusion: today nothing technical prevents a write to AMAN through the device bridge except the session's conduct, and no VNTI repository exists. Both must change before implementation.

## 2. Target arrangement

| Item | Arrangement |
|---|---|
| VNTI repository | GitHub repository `alsadderwork-coder/VNTI` (public by Ahmad's decision, 14 December 2026), attached to the VNTI project in Claude Code. The only repository Claude Code can push to for this project. Branch protection on `main`; Claude works on feature branches and opens pull requests; the user merges |
| AMAN reference | Keep AMAN off the cloud session's repository list. Ahmad decided on 14 December 2026 that the AMAN folder stays connected as is (not read-only); the rule is that nothing in it is changed; access is read commands only, with no git commands. Alternative if a cloud copy is wanted: a curated, sanitised snapshot of the specific AMAN folders named in the capability matrix, reviewed for secrets first (AMAN configuration contains committed secret values) |
| Other repositories | Unrelated repositories stay unattached to VNTI threads |
| CI/CD | During implementation: GitHub Actions on the public repository, calling build and test scripts kept in the repository; no Azure DevOps connection to GitHub. After implementation the project moves to Azure DevOps (Ahmad, 14 December 2026) and pipelines are connected then |
| Secrets | None in the repository or prompts. Cloud environment secrets only for development-only values (for example a synthetic database password for local containers). Production, pilot, HSM, signing and government credentials never enter the cloud environment |
| Network | Cloud environment egress limited to package registries, GitHub and documentation sites; no route to AMAN environments, the AMAN source host, or any government endpoint |

## 3. Local development stack (in the cloud container and on developer machines)

Containers via docker compose in `deploy/local/`: PostgreSQL (three databases: hub, vault, one node per test country, two nodes for isolation tests), Kafka (single broker, KRaft), Redis, S3-compatible object storage, synthetic users seeded into the VNTI token service, and VNTI simulators (KYC, payment, screening, federation peer). Verified 14 December 2026: the Docker CLI is installed and `dockerd` starts as root in the container. Anonymous Docker Hub pulls return HTTP 429; with `{"registry-mirrors":["https://mirror.gcr.io"]}` in `/etc/docker/daemon.json`, `postgres:17-alpine` pulls. The .NET 10 SDK is not preinstalled and `builds.dotnet.microsoft.com` is blocked by the network policy; `apt-get install dotnet-sdk-10.0` from the Ubuntu 24.04 archive works (SDK 10.0.116). Integration tests use Testcontainers against this Docker daemon.

## 4. Data rules

- Synthetic data only; generators produce obviously fictitious names and document numbers.
- No AMAN database dumps, seeds, test data, logs or configuration.
- No real traveller, biometric, bank or government data, including "sanitised" samples, without explicit approval (SRS 18.3 item 2).

## 5. Acceptance (SRS 18.3)

1. Claude Code can read approved AMAN source without write permission: met by conduct only, since the folder stays writable by Ahmad's decision; this is a recorded deviation from SRS 18.3.
2. Claude Code can modify and test only the VNTI repository: only VNTI attached; branch protection on `main`.
3. VNTI builds and tests without AMAN: CI has no AMAN feed, no AMAN reference (architecture test).
4. All external services are local containers or simulators.
5. Secret scanning and history scanning pass on the VNTI repository.
6. A clean environment is recreated from `deploy/local/README.md` steps.

## 6. Actions for the user

1. Done: `alsadderwork-coder/VNTI` created and added to the project on 14 December 2026; public by Ahmad's decision. AMAN security findings are not pushed until Ahmad decides on them.
2. Done: AMAN folder stays connected as is (decision 14 December 2026).
3. Done: GitHub with GitHub Actions during implementation, move to Azure DevOps afterwards. Claude Code cloud sessions work with GitHub repositories, so GitHub must stay at least as a mirror if development continues from here after the move.
4. AMAN findings reported to the AMAN owners (outside VNTI scope; not published here).
