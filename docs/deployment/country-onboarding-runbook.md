# Country onboarding runbook

Brings a new destination country onto VNTI with its own National Node. The country owns its root of trust; the operator only publishes (ADR-002). Steps marked (country) are done by the country's own staff; (operator) by the platform operator.

## 0. Before starting

- Signed participation agreement and the legal basis for each data category the country will receive (SRS 3.3). Record the claim sets its law withholds from the traveller's disclosure log (`Disclosure:Withhold`, assumption A15). Enter the citations in the node's legal-basis register (`Node:LegalBasis`, ADR-033 R3): enrolment, retention, cross-border transfer, and one data exchange instrument per member already in the programme; every existing member adds an exchange entry for the new country. Until then the new node cannot publish products.
- Programme settings: participation (`full` or `lanesOnly`), the member countries whose lane credentials its lanes accept (`laneRecognition`), and, if the country runs a national ETA or eVisa, the contract for its `INationalAuthorisationProvider` adapter in `Platform/Business/Vnti.Business.<CC>` (ADR-033 R2).
- Hosting decision: the country's own cluster (production) or the pilot cluster (namespace only).
- Named people: two root key custodians, a country administrator, a DBA, a security contact.

## 1. Root of trust (country, offline, dual control)

1. Generate the country root key on an offline machine: `openssl genpkey -algorithm RSA -pkeyopt rsa_keygen_bits:3072 -out <cc>-root.pem`. Keep it offline; it signs only trust entries and revocations.
2. Export its public JWK: `dotnet Vnti.Admin.dll trust public-jwk --key <cc>-root.pem`.
3. Hand the public JWK to the operator and to every other participating deployment through an out-of-band channel (in person or signed letter) and confirm its thumbprint (`kid`) by phone. Each deployment's owner adds it to its own `vnti-pinned-roots` ConfigMap (`pinned-roots.json`, trust bundle format, roots only; `Federation__PinnedRootsPath`). Roots in the distributed bundle are then ignored, so the bundle publisher cannot substitute a country's root. The pilot pins roots from the bundle for convenience.

## 2. Deployment keys (country)

Generate in the country's environment (RSA 3072, PKCS#8 PEM): `node-token.pem`, `node-credential.pem`, `node-federation.pem`. Create the field keys (`Crypto__Node__FieldKey`, `Crypto__Node__LookupKey`, 32 random bytes each, base64) and a key id. Store them in the namespace secrets listed in kubernetes.md. Back the field keys up with the custodians: without them the node's personal fields cannot be read.

## 3. Trust entry (country, offline)

1. `dotnet Vnti.Admin.dll trust public-jwk --key node-federation.pem` in the country environment; carry the public JWK file to the offline machine.
2. Sign: `dotnet Vnti.Admin.dll trust sign-entry --authority <CC> --deployment node:<CC> --country <CC> --root-key <cc>-root.pem --key node-federation.pem --days 365` (the tool takes the public part of the PEM; give it a public-key PEM when only that is on the offline machine).
3. Send the signed entry to the operator.

## 4. Publish (operator)

`dotnet Vnti.Admin.dll trust bundle-add --bundle trust-bundle.json --entry <jws>`, then update the `vnti-trust-bundle` ConfigMap in every deployment's namespace (hub and all nodes). Hosts reload within a minute; a rejected entry is logged as "Trust entry rejected". The operator cannot change a country's entry: a node entry is accepted only when the country's own root, pinned locally by each deployment (step 1), signed it.

## 5. Database (country DBA)

Create `vnti_node_<cc>` on PostgreSQL 17 with a migration role and an application role. The migration job creates every table with `country_code CHECK (country_code = '<CC>')`.

## 6. Release (country or operator)

Add the country to the environment file (`countries:` with `code`, `nodeHost`, `portalHost`, `replicas`), then `helmfile -e <env> apply`. Add the node to the hub's `Federation__Peers__node_<CC>`, and to `Federation__Peers__node_<CC>` of every other country's node, which asks it for grant tokens (ADR-047). The platform chart does both from `members`.

## 7. Country configuration (country administrator, government portal)

- Invite staff (Country administrator role, then supervisors and officers).
- Products, fee lines and decision targets; publish them (they appear in the hub catalogue).
- Notification templates in each language the country serves.
- Carrier check service level and fallback (FR-CRE-012).
- Register verifiers (border, carriers) with their public keys and claim sets.
- CSCA certificates for passport chip checks, imported by one administrator and approved by a second (FR-ID-016).
- Integration adapters (FR-INT-003): declare each provider; until contracts exist the node uses simulators, which must not be used with real travellers.

## 8. Acceptance (both)

Run the walkthrough on synthetic data: application, payment, decision, wallet issuance, carrier check, OpenID4VP presentation, refund. Check the audit chain verification, the disclosure log entries and that the hub holds no case content of the country.

## 9. Operations hand-over

Agree recovery point and time objectives and the backup method (backup-restore.md), alert contacts, and the key rotation calendar (step 10).

## 10. Rotation and revocation

- Planned rotation: generate the new federation key, sign an entry listing old and new keys (`--key old.pem --key new.pem`), publish, switch the node to the new key, then sign and publish an entry with the new key only. An older entry can never replace a newer one.
- Compromise: sign a revocation for the key id (`revoke --kid <kid>`), publish it with `bundle-add --revocation`, then rotate as above. A revoked key id is never trusted again for that deployment, even if a later entry lists it.
- Root rotation or root compromise: needs a new out-of-band pinning with the operator (step 1); there is no automated root rollover.
