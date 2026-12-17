# ADR-050: Jordan as a simulated member country, its civil register and PKD page, Syria as a non-member, seed files in Vnti.Admin

Status: Accepted for implementation (Ahmad, 17 December 2026, 10:07 and 10:11 UTC)
Date: 17 December 2026
Deciders: Ahmad (product owner and architect)
Amends: ADR-033 D1 (demo countries), ADR-042 (where country seed packs live), ADR-044 (Vnti.Simulation, Vnti.Admin)

## Context

Ahmad (10:07 UTC) found seed data inside Vnti.Api.Main. He also asked for the simulation to behave like AMAN's: it holds a profile for a person of a country and then sends requests to that country. Jordan was his suggested simulation country.

His answer at 10:11 UTC:

> "Jordan as a member country, however i need an extra page for jordan only to add person on the database to mimic that this person is really exist and this is his personal image and upload the pkd to it to verify the cycle, we can also Syria as a non member for integration"

What AMAN does, read in its source (read only):

- AMAN's simulation is its own API and web app. Staff create person profiles there (passport data, face, fingerprints, iris) and the simulation then acts as the devices and outside systems that call AMAN.
- AMAN's seed data lives in its admin tool as dated JSON files (`<name>-<yyyyMMddHHmm>.<Type>.json`). Each file is applied once and recorded with its checksum in a seed history table.

What VNTI already had:

- Vnti.Simulation.Api already simulated every outside system: KYC, chip issuer and CSCA trust material, payments, screening, SLTD, national register, identity sessions, card bureau, mailbox, outages, verifier and border feeds.
- It also had a demo seeder that drives synthetic travellers through the public APIs.
- It had no person records: every KYC check passed or failed on triggers in the passport number or face reference.

## Decision

1. **Jordan is a member country of the demo** (JO, JOR, JOD, Asia/Amman). It is in the default local stack next to JM, TT and BB.
   - It has its own home service, node, integration hosts, Business host `Vnti.Business.Jordan`, ops console and portals.
   - Its local ports are home 5109, node 5209, integration 5119 and 5219, ops console 5408, traveller portal 3010 and government portal 3017.
   - Its seed pack is `JO-202612171100.CountryPack.json`. It holds a synthetic visit visa, `JO-VISIT-30`, and the home approval product `JO-HOME-APPROVAL`, in English and Arabic.
   - Only the name, codes, currency and port names are real. Fees, rules, documents and all text are synthetic.
2. **Jordan's simulated civil register and PKD page** is at `/registry/jor` in the simulators, and is for Jordan only.
   - **Add a person:** names, date of birth, sex, national number, passport number and expiry, and a personal photo (JPEG or PNG, up to 2 MB).
   - **Upload PKD material:**
     - Accepted files: a CSCA certificate (PEM or DER), a CRL, a CSCA Master List (CMS SignedData, Doc 9303 Part 12) or an LDIF download.
     - Only CA certificates with C=JO are kept.
     - A CRL is matched to its CSCA by issuer name.
     - The master list signature is not verified, because each CSCA goes through the home trust store on its own.
   - **Storage:** records stay in the simulators' own PostgreSQL database (`vnti_simulation`, created by the simulator). Without a connection string they stay in memory.
   - **Real data:** the page is the place where real data may be entered, on the owner's own stack only. Nothing from it is committed, seeded or logged. The local stack turns it on; a hosted demo (Staging) does not.
3. **KYC uses the register.** When the register is on with `Enforce`:
   - A JOR passport passes document authenticity (method `civil-registry-lookup`) only when its number, names and date of birth match a person on the register and the passport has not expired.
   - Face match is still simulated by the capture reference. With a register photo, its method reads "1:1 against civil register photo (simulated)".
   - Integration tests and stacks without Jordan keep the old trigger behaviour.
4. **Uploaded CSCAs reach Passive Authentication.**
   - `/chip/v1/trust-material` also serves the uploaded CSCAs with their newest CRL.
   - The pilot trust store seeder in each home service now refreshes every `Seed:TrustMaterialRefreshSeconds` (default 60; 0 = only at start-up). It imports and approves new CSCAs, and takes a CRL newer than the one held.
   - Anchors that an administrator withdrew, or that are awaiting approval, are left alone.
   - A chip read by the traveller app is checked against them. Without a current CRL the result is inconclusive, as before.
   - The seeder refuses to run in Production, as before.
5. **Syria is the non-member nationality of the demo.** One synthetic demo traveller is Syrian (SYR) and registers at a member's home as a visitor (ADR-030/031).
   - Demo travellers who are nationals of a member in the stack (JAM, TTO, JOR) register at their own country's home.
   - The simulators (`DemoSeedOptions.HomeOf`) and the dev secrets tool (`DemoData.HomeOf`) use the same rule. An integration test keeps the two equal.
   - Jordanian demo travellers are put on the register as synthetic records, so their KYC passes.
6. **Seed files follow AMAN.**
   - The country packs moved from `Vnti.Api.Main/SeedData/<CC>.json` to `Vnti.Admin/Data/Seeds/<CC>-<yyyyMMddHHmm>.CountryPack.json`, linked into the API hosts at build time.
   - The node still applies its own pack through its own services (validation, publication, dual control). Each part (`sample`, `pack`) is recorded once in a new `seed_history` table with its SHA-256 checksum (node migration 0034).
   - A file changed after it was applied is reported, not applied again.
   - `vnti-admin seed status [country]` lists the files and, given `VNTI_MIGRATOR_CONNECTION`, shows each part as pending, applied or changed.
   - Running the node's service graph inside Vnti.Admin, as AMAN's admin tool does for its single store, was rejected: VNTI applies a pack per country through that country's node.

## Consequences

- The default local stack is four countries: about 20 .NET processes, roughly 0.7 GB more memory than three countries.
- An existing local stack must be reset to add Jordan (new secrets and databases), as for any new country.
- The simulators now depend on PostgreSQL in compose.
- Real PKD material and personal data entered on the page stay in the local `pgdata` volume. Removing the volume removes them.
- Helm: `jo` is in the platform chart's country table and in the k8s-local sites. The pilot and Azure environments are unchanged. The civil register is not enabled in Helm.

## Alternatives considered

- A file store for the register instead of PostgreSQL: simpler, but Ahmad asked for a database, and the volume handling would be new.
- Checking every JOR passport against the register even when it is empty: this breaks the existing integration tests, which use JOR as a non-member nationality. The rule is now a switch (`Enforce`) that the local stack sets.
- Keeping the face match against the register photo: a simulator cannot compare faces honestly. The photo is kept as the reference image a real civil ID provider would use, and the outcome stays simulated.
