# ADR-067: Workflow connections managed in the government portal

Status: Accepted for implementation (Ahmad, 19 December 2026 08:52 UTC, officer portal walkthrough item 26). Details are assumptions A307 to A309.
Date: 19 December 2026
Amends: ADR-038 (HTTP steps call named connections from deployment configuration)

## Decision

1. A Connections page under Configuration lists the connections HTTP steps may call: name, base URL, allowed host, authentication header and scheme, timeout and description. The secret is write-only: the portal shows only whether one is set.
2. Adding, changing or removing a connection is a proposal by one administrator (permission `connections.manage`) that takes effect only when a different administrator approves it. The proposer may withdraw it. Applied rows stay as history.
3. The connection's host must equal its allowed host and, when the deployment lists `Workflow:AllowedHosts`, be on that list as well: the deployment list stays the outer bound. Connections from deployment configuration remain, are read-only in the portal, and a portal connection cannot take their names.
4. The secret is encrypted with the deployment's field key (the same protector as other protected fields), cached only in encrypted form, and decrypted only when a step calls the connection.

## Consequences

- Node migration 0048.
- There is no external secret store in the pilot; a country that has one can move the secrets there later behind the same page.
