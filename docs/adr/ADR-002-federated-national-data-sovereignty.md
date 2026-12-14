# ADR-002: Federated national data sovereignty (Platform Hub and National Nodes)

Status: Accepted in part (profile and transfer model chosen by Ahmad, 14 December 2026); baseline approval pending
Date: 14 December 2026
Deciders: Ahmad (product owner and architect)

## Context

SRS requires national control of national records, no cross-country search, purpose-bound exchange, and support for both dedicated national and shared deployments (9.5, FR-FED-*). The reusable traveller profile has no defined controller (srs-analysis A1).

## Decision

Split ownership into a Platform Hub (traveller accounts, Traveller Vault, public catalogue mirror, trust registry, federation routing) and one National Node per destination (cases, workflow, policy, payments, authorisations, national data). Hub and nodes communicate only through the Federation Gateway protocol (mTLS, signed envelopes, replay protection), in every deployment pattern. Destinations receive a consented submission package; they never query the vault.

Profile and transfer model (chosen 14 December 2026): the reusable traveller profile lives in the Hub Traveller Vault. When a traveller applies to a destination, the application is created in that destination's National Node database, and the vault pushes only the consented submission package for that application to that node. Nothing is replicated to countries the traveller has not applied to. Data held by a node is encrypted under that node's own keys, and its plaintext never leaves the node except through the disclosure paths in docs/architecture/data-isolation-strategy.md section 5.

Root of trust (decided by Ahmad, 14 December 2026): each country holds its own root key, registered out of band at onboarding under dual control. Trust registry entries about a country (its node, issuer, verifier, carrier and CSCA entries, and its mTLS certificates) are signed by that country's root; nodes pin peer roots; the operator only publishes signed entries and cannot add or replace a country's keys.

AMAN's sync tool is not used between countries or between the hub and nodes. It may be considered only inside one country's own deployment boundary (see ADR-015).

## Consequences

Pattern A and Pattern B become deployment choices. A protocol must exist from Milestone 0b, which adds early work. Traveller-visible status requires a projection in the hub.

## Alternatives considered

Replicate every country's applications to all other deployments, encrypted under the originating country's key (raised 14 December 2026): rejected. It conflicts with SRS 2.4 (no unrestricted access to another country's database), 9.5 Pattern A (country data and keys stay in its approved environment), 9.7 (cross-country events go through the federation gateway, not broadcast), 10.2 (no global index) and 10.3 (opaque ids and signed attestations), and FR-FED-002, 003, 005 and 007. Change data capture replicates whole rows, so unencrypted columns (ids, status, timestamps) would travel in clear. Ciphertext the receiving country cannot decrypt would not make the profile reusable either (AT-001, AT-005).

Profile held by the first destination country and attested to later destinations: rejected. It makes one country the gatekeeper for a traveller's applications to other countries.

Single shared deployment with database per country: simpler for the pilot, but every country's credentials live in one process and Pattern A becomes a later re-architecture. Kept as fallback if the protocol spike fails.
