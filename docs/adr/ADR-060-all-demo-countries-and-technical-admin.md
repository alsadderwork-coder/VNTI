# ADR-060: All demo countries (Caribbean, Jordan, ten African markets) and a Technical Admin per country

Status: Accepted for implementation (Ahmad, 18 December 2026, 06:28 to 06:39 UTC; decision card 06:31 UTC "Caribbean + Jordan; Africa on a switch")
Date: 18 December 2026
Deciders: Ahmad (product owner and architect)
Amends: ADR-033 D1 (demo countries), ADR-050 (Jordan), ADR-039 and ADR-052 (staff roles)

## Context

Ahmad (06:28 UTC): "now lets add all the countries ... lets add them all , also this will not change any thing for now as all of them are using the simulation correct ?" To the question whether the ten African initial markets should be added too (06:29 UTC): "yes also add them". On the card about the default set he chose the Caribbean countries and Jordan by default, Africa on a switch. 06:39 UTC: "also add user "Technical Admin" per country in the same pull request that will have all the permissions for the country , you might need to add new role". 06:49 UTC: the traveller home page of his local stack listed only two member countries.

Checked in the code on 18 December 2026: every Business host registers only simulator adapters (payment, KYC, identity session, border, national ETA, screening, SLTD, financial evidence, card print, notifications). Nothing real is called by any country.

## Decision

1. **Nineteen demo member countries.** The eight Caribbean countries and Jordan as before, plus Kenya (KE, KEN, KES), Rwanda (RW, RWA, RWF), Uganda (UG, UGA, UGX), Ghana (GH, GHA, GHS), Nigeria (NG, NGA, NGN), Senegal (SN, SEN, XOF), Côte d'Ivoire (CI, CIV, XOF), Angola (AO, AGO, AOA), Zambia (ZM, ZMB, ZMW) and South Africa (ZA, ZAF, ZAR). Each new country has a Business host `Vnti.Business.<Name>` (simulators only), a seed pack `<CC>-202612180700.CountryPack.json` (the pre-clearance service and home approval, from the Jordan pack, per-country payment), a synthetic platform fee, a Helm country entry, simulator names and time zones, and an entry in the app's member list. Only names, codes, currencies and time zones are real; fees and everything else are synthetic.
2. **Default set and switch.** Docker Compose starts the Caribbean eight and Jordan by default (nine countries, 66 containers; the `caribbean-all` profile is gone). The African ten carry the compose profile `africa` and need `VNTI_COUNTRIES` with all 19 codes. Ports for the new slots: traveller portals 3101 to 3110, government portals 3111 to 3120, home APIs 5121 to 5130 (integration 5131 to 5140), nodes 5221 to 5230 (integration 5231 to 5240); the existing nine keep theirs. The local Kubernetes environment runs the nine; the African sites are in `values.yaml` and are added to the sites list to run them.
3. **PostgreSQL connections.** The local PostgreSQL now starts with `max_connections=1000`. With the default of 100, four countries already used about the whole limit (nine countries hold about 210 connections), and the hosts that lost the race stopped with "too many clients". A home that is down publishes no country profile and a node that is down sends none, so the traveller's "Choose your nationality" list showed only the members that had started: this was the cause of the two-country list.
4. **Technical Admin.** New built-in role `technical-admin` ("Technical administrator", "المدير التقني") whose permissions are the union of the node staff roles (officer, supervisor, country administrator, citizen profile reviewer and administrator), computed from them so it stays complete. It may take any review task. Dual control still needs a second person, and attribute rules (ADR-055) apply as to anyone. It does not hold the relying-party (`authorisations.verify`) or member-country exchange permissions, which belong to other kinds of account, and it is not offered as a role for integration clients. Each country's dev setup seeds `technical-admin@<cc>.vnti.test` ("Technical Admin <CC>").

## Consequences

- Measured on 18 December 2026 (16 GB, 4 vCPU machine, `docker stats` a few minutes after start): nine countries about 5.5 GB, 19 countries about 13 GB (136 containers). The smoke test passed for both sets; with 19 countries one check first timed out with under 0.5 GB free and passed on a re-run.
- A hosted demo needs 4 certificate names per country plus one: 77 for 19 countries, more than Let's Encrypt's 50 new certificates per registered domain per 7 days. Hosting all 19 at once needs a wildcard certificate (not built, O32) or a second week.
- Country profiles between 19 countries settle within a few minutes after start, while member grants are still being exchanged; the outbox retries the refused deliveries.
- The Technical Admin reads case content and citizen profile work; the country administrator role, which does not read case content, stays for deployments that keep those duties apart.
- Jamaica's single-payment exchange rates (seed pack, already applied) do not list the African currencies; a JM-first application that adds an African country therefore pays that country's fee separately, as the existing rule says when a rate is missing.
