# ADR-042: Choice questions with lookups, country seed packs, and the leftovers of ADR-040/041

Status: Accepted for implementation (15 December 2026). Ahmad (17:39 UTC): "Go", then "make a proper seed data taking in consideration the visa process for each country of the selected countries, the seeding should include the workflow, http request, lookups, messages, translations etc", all in one PR together with production branding of the mobile app, an Android emulator run and an iOS build. Readings he has not confirmed are assumptions A138 to A147.

## Context

- Questions were free text, number or date. Real entry processes ask closed questions (purpose of travel, port of entry, accommodation), and a workflow branch can only rely on an answer whose values are known.
- Notification templates accepted English and Arabic only, while service content already takes any ISO 639 language (ADR-040 amendment). Haiti works in French and Haitian Creole, Suriname in Dutch.
- The demo countries' sample products are synthetic and identical in shape. The research notes (docs/research/market-assessment-notes, master copy only) hold the verified public entry rules for the eight Caribbean countries.

## Decision

1. **Choice questions and lookups.** A question may be of kind `choice` and name one of the product version's `lookups`: a named list (lowercase name, at most 30 lists) of options, each a code (letters, digits, `-`, `_`) and a label per language (at most 300 options). Labels and hints of questions are per language. The node validates lookups at publication and the home again on the mirror; the home refuses an answer that is not one of the codes before anything is sent, and the node refuses it at intake (`answers-invalid`). Conditions read `answer.<id>` as the code.
2. **Templates in any language.** A notification template takes any valid ISO 639 tag. The home picks the traveller's exact language, then the same primary language, then English, then its built-in text. The editor offers en, ar, es, fr, ht, nl and pt first.
3. **Country seed packs.** Each demo country's seed file may carry a `pack`: extra products modelled on the country's published entry rules, with lookups (purpose, the country's real airports, sea ports and land crossings, accommodation, occupation), translations, workflows (parallel screening and SLTD, HTTP steps to the national register, branch cases on HTTP outputs and answers, notification steps, human task outcomes, card issuance, the trip path) and notification templates in the country's languages. The node seeds a pack only with `Seed:CountryPack=true` (demo stacks; the tests keep the plain sample), skips a pack product whose workflow this node cannot run (for example without the `national-register` connection), and seeds templates only when the node has none.
4. **What is real and what is not.** The entry rule each product models, its source and the source date are real and named in the product's content (official sources first; secondary sources are said to be secondary). Fees (except Suriname's USD 50 entry fee), documents, processing times, the national register's answers and every translation are synthetic and marked "demo content, not official". A rule with conflicting sources is not encoded as fact (Suriname and Haitian nationals).
5. **Simulated national register.** The simulator answers `POST /national/v1/{country}/history`, `/entry-fee`, `/free-movement` and `/arrival-card` from the application number and nationality only, deterministically.

### Leftovers built in the same round

6. **Mobile app parity (ADR-040, ADR-041).** Service pages with fees, documents, rich content and FAQ, choice questions, document upload with the application, sealed answers checked against pinned roots, and the production look (icon, splash, theme with dark mode, backgrounds, status chips, empty states).
7. **Pinned destination roots (O13).** The app build carries `pinned-roots.json` (country roots from the operator's trust bundle; DevSetup writes `app-pinned-roots.json`). Before sealing answers the app checks the destination's signed trust entry against the pinned root and that the served key is the entry's encryption key. A debug build without pinned roots falls back to the served key; a release build refuses.
8. **Document scanning hook (O14).** `IDocumentScanner` runs before an upload is stored: `Attachments:Scanner` = `none` (default) or `simulator` (flags the EICAR test string). An infected file is refused; with `Attachments:RequireScan` an unscanned file is refused too. The verdict and engine are stored with the attachment (Vault migration 0024).
9. **Trips (O15, partly).** The designer's dry run can follow the trip path after a grant (air, sea or land), and the home reminds the traveller N days before arrival (`Home:Programme:TripReminderDays`, default 2) with the trip's current answer. A liveness re-check at trip time stays open.
10. **Paging.** Applications and authorisations lists page on the server (`page`, `size`, total in `X-Total-Count`); the body stays a list so existing clients keep working.
11. **Mobile CI.** Job `android-emulator` installs a debug APK on an x86_64 API 34 emulator, starts it and fails on a crash. Job `ios-simulator` builds for the iOS simulator on a macOS runner without signing and starts the app on an iPhone simulator; it does not block the pipeline yet, because the .NET iOS workload requires an exact Xcode version that the runner image may not have.

## Consequences

- `ProductDefinition.Lookups`, `QuestionDefinition.Labels/Hint/Lookup`, `LookupOption`; content checks shared by node and home (`Lookup.Validate`, `Lookup.InvalidChoice`).
- The government portal's service editor gets a Questions tab; the traveller portal and the app render choice questions in the reader's language.
- Seed files grow to about 2,000 lines each; they are data, validated by `CountryPackTests` (unit) and `CountryPackTests` (integration).
- Not built: real national register integrations, an official review of any pack content, a real malware scanner, store signing for Android and iOS.
