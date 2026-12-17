# ADR-057: PKD certificates, pulled by API or uploaded, behind their own permission

Status: Accepted for implementation (Ahmad, 17 December 2026, 17:58 UTC)
Date: 17 December 2026
Deciders: Ahmad (product owner and architect)
Amends: ADR-014 (chip Passive Authentication trust store), ADR-052 (government portal sections)

## Context

Ahmad (17:58 UTC):

> "Now add new page to pull the pkd certificate by api and add it in the system or user can upload it But don't forget to add the permission"

Before this ADR the home service's CSCA trust store (`/profiles/trust-store`, permission `profiles.trust-store`) took one pasted certificate at a time, with dual approval and one CRL per anchor. The simulator's Jordan register page (ADR-050) took PKD files, but only for the simulator's own chip issuer. A country that receives a master list or a PKD download had to paste every CSCA by hand.

## Decision

1. **PKD sources** (home store, table `pkd_source`, migration Home 0013). A source has a name, an address, an optional list of issuing states (alpha-3) to keep, an enabled flag and a pull interval in hours (0 = only by hand, at most 720).
2. **Pull by API.** "Pull now" downloads the source; the home jobs worker (`HomeJobsWorker`) pulls the enabled sources whose interval has passed. The download:
   - must be `https` (plain `http` only when `TrustStore:Pkd:AllowHttp` is set, which the development stack does for the simulator);
   - must go to a host listed in `TrustStore:Pkd:AllowedHosts` (empty = no pull at all), with no user name or password in the address;
   - follows no redirects, stops at `TrustStore:Pkd:MaxMegabytes` (64) and `TimeoutSeconds` (60).
3. **Upload.** The same import takes a file chosen in the browser (up to 64 MB; the government portal's `BODY_SIZE_LIMIT` is 70M in compose and Helm).
4. **Formats read** (`PkdReader`): a CSCA master list (CMS SignedData, content type 2.23.136.1.1.2 of ICAO Doc 9303 Part 12), LDIF (folded lines; `cACertificate;binary`, `userCertificate;binary`, `certificateRevocationList;binary`, `pkdMasterListContent`), PEM (certificates and CRLs) and DER.
5. **A master list's signature is checked.** A master list whose CMS signature does not verify is refused. The signer is chained against the trust store's active anchors and the certificates in the same file, and the run records "already trusted" or "in this file, not yet trusted".
6. **Nothing becomes trusted without a second person.** Every new CA certificate is staged as a trust anchor in `PendingApproval`, labelled with the source or file name, exactly as a pasted one. The existing trust store page approves it, and the person who ran the import cannot approve it (403). Certificates already present are counted as duplicates; certificates that are not CA certificates, whose country is unknown, or that the source's country filter excludes are skipped.
7. **CRLs** are applied to the anchor whose subject matches the CRL issuer, only when the CRL's signature verifies against that anchor and it is newer than the one held.
8. **Permission.** New home permission `trust-store.sync` (platform administrator role) and node permission `profiles.pkd-sync` (profile administrator role), mapped to each other for the one staff account per country (ADR-052). The page `/profiles/pkd` in the government portal, every API route (`/api/platform/pkd`) and the menu entry require it. A profile reviewer gets 403.
9. **Audit.** Each staged certificate and each run (pull, scheduled or upload) is audited; the page shows the last runs with counts and the problem, if any.
10. **Simulator.** The simulator publishes a synthetic PKD for the demo countries: `/pkd/v1/masterlist.ml` (master list signed by a synthetic Jordan master list signer), `/pkd/v1/download.ldif` and `/pkd/v1/download.pem`. The synthetic CSCAs now carry their country's alpha-2 code in `C` (they still say "Synthetic" and "VNTI pilot simulator" in their names).

## What this does not do

- It does not connect to the ICAO PKD. Access to the ICAO PKD's download and LDAP services depends on PKD participation and its terms; this ADR has not verified their current interface. A country points a source at whatever it is entitled to use (its own national PKD mirror, a master list published by another state, or a file it downloaded).
- Deviation lists and document signer certificates are not used for trust: Passive Authentication takes the document signer from the chip (SOD) and chains it to the CSCA, as before.

## Consequences

- One master list import stages all its CSCAs in one step; a second administrator still approves each one.
- A host must be on the allow list before anyone can pull from it, so the page cannot be used to make the home service call arbitrary addresses.
- New settings for existing local stacks: `docker compose up devsetup` appends `TrustStore__Pkd__AllowedHosts__0=simulators` and `TrustStore__Pkd__AllowHttp=true` to the home env files, then the migrator and the home containers are restarted.
- Tests: `PkdReaderTests` (folded LDIF, master list valid and tampered, unreadable file); `PkdSyncTests` (host not on the allow list refused, master list pull from the simulator, PEM upload with a country filter and a CRL, staged anchor cannot be approved by the importer, reviewer refused).
