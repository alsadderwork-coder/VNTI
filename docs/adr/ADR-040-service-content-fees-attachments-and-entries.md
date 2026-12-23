# ADR-040: Service content, fee breakdown, required attachments and entry limits

Status: Accepted for implementation (15 December 2026). Requested by Ahmad (16:22 UTC): "build a service setup fees page for each country with fees breakdown and a cms page that will be reflected on the client for each page like attachments required, fees, number of usage". He chose "Upload with the application" on the attachments card (16:23 UTC). Readings he has not confirmed are assumptions A121 to A128.
Date: 15 December 2026

## Context

A product version already carries fee lines, questions, validity, maximum stay and the workflow. It is approved by two people and mirrored to every home catalogue (ADR-007, ADR-031). What travellers saw was a one-line description, badges and a fee list. The definition had no text a country could write for travellers, no list of documents to attach, and no limit on the number of entries. The only way to change fees was editing JSON on the Products page.

## Decisions

### 1. Service content lives in the product version

- A version gets optional `content`: summary, eligibility, how to apply, processing, and frequently asked questions, each in English and Arabic (`{ en, ar }`).
- The content is plain text with paragraphs. No HTML or markdown is stored or rendered, so nothing a country writes can run in the portal.
- The content is published, approved and mirrored with the rest of the version. Travellers see only approved text, and every application stays pinned to the text of its version.
- The government portal has a services page (`/services`) and an editor per version (`/services/{versionId}`) with tabs: content, documents, fees, entries and a traveller preview. It edits only drafts. Publication uses the existing two-person flow with its change note.

### 2. Fee breakdown

- Fee lines get an optional Arabic label and a description.
- A fees page (`/fees`) shows, for every product of the country, the current and draft versions as a breakdown. Each line shows the amount, who receives it, the tax included at the line's rate, whether it applies to every application or only when expedited, and the exempt nationalities. The operator's platform fee comes from the signed schedule (ADR-032). The page totals standard and expedited applications.
- The node computes the breakdown (`GET /products/{id}/fees`) with the same calculator that quotes applications, so the page cannot disagree with what travellers pay.
- When a version is published, the platform fee in force is copied into the publication as `platformFee`. The traveller's service page shows it as part of the indicative total. The quote at submission remains the amount charged.

### 3. Required attachments, uploaded with the application

- A version may list up to 8 attachment requirements. Each has a code, a label and a hint in English and Arabic, whether it is required, the accepted formats (PDF, JPEG, PNG) and a maximum size of up to 5 MB.
- The traveller uploads each document to their home service before submitting. The home checks the format by content, not by name, and checks the size. It stores the file encrypted with the vault field key and lists it only to its owner. An upload is tied to one destination and service and expires after 7 days if it is not used.
- On submission the home checks that every required attachment is present. It then sends the files in that destination's package only, together with no more than 10 MB per application. Each file goes only to the destination it was uploaded for. The disclosed fields list `attachments`, and the consent record names them.
- The node stores each file encrypted with its own field key, apart from the package, and stores the package without the file contents. Officers holding `applications.read` can list and open the files. Every opening is audited. Retention redaction deletes the files with the rest of the case content.
- No antivirus engine exists in the pilot: only content signatures and sizes are checked. A real scanner is an open item (O14).

### 4. Entry limit ("number of usage")

- A version may set `maxEntries`. No value means multiple entries; 1 means a single entry.
- The limit is copied to the authorisation at grant.
- Verification (`/verification/check`) returns the entries allowed and used. Its result is `entries-used` once the limit is reached, so a carrier or a border officer sees that the authorisation is spent.
- An entry recorded beyond the limit opens a movement discrepancy of kind `EntryLimitExceeded`. Like every discrepancy, it is reviewed and is not a violation until then.
- The traveller's service page shows "single entry", "multiple entries" or "N entries".

## Consequences

- Contracts gain optional fields only: `ProductPublication.Content`, `Attachments`, `MaxEntries`, `PlatformFee`; `FeeLineDefinition.LabelAr` and `Description`; `SubmissionPackageV1.Attachments`; `VerificationResult.EntriesAllowed` and `EntriesUsed`. Older messages still read.
- Migrations: Vault 0022 (traveller attachments), Node 0029 (case attachments, authorisation entry limit, discrepancy kind).
- Packages with attachments are larger. The federation request limit stays at the server default (30 MB), and the 10 MB cap per application keeps a signed envelope well under it. (Corrected 23 December 2026: the receiver refused envelopes over 1 MB and its signature check any over 250 KB; both now use `FederationProtocol.MaxEnvelopeBytes`, 30 MB, and so does the ingress.)

## Amendment (15 December 2026): rich text and any number of languages

Ahmad (16:52 UTC): "For the content we could use an html editor, and make sure that would not be only for two language, it could be more."

- **Editor and storage.** The government portal uses a WYSIWYG editor (Tiptap 3, MIT licence, `@tiptap/core`, `@tiptap/starter-kit`, `@tiptap/pm`). Content is stored as the editor's structured document (ProseMirror JSON), never as HTML, so no HTML sanitiser is needed and no markup reaches a browser unchecked.
- **Allowlist.** `RichDocument` in Core accepts only: doc, paragraph, heading (levels 2 to 4), bullet and numbered lists, list items, quotation, horizontal rule, hard break and text; marks bold, italic, underline, strike and link with an `https:` or `mailto:` address; at most 2,000 nodes, depth 12, 20,000 characters. The node checks it when a version is validated and published; each home service checks it again when it mirrors the publication and refuses a publication that fails (defence in depth against a compromised or older node).
- **Rendering.** Both portals render the document with their own component (`@vnti/ui/rich-text.svelte`), element by element; links open with `rel="noopener noreferrer"`.
- **Languages.** Plain fields are `LocalText` and formatted fields `RichText`: dictionaries keyed by language tag (`en`, `fr`, `pt-BR`), at most 12. A product has a default language (English unless set) that is required; any other language falls back to it field by field. Fee labels (`labels`, replacing `labelAr`) and descriptions and document labels and hints use the same dictionaries. The traveller picks the content language on the service page. The portals' own interface stays English and Arabic.
- Details are assumptions A129 and A130; A123 is amended. SRS 2.3 amends FR-DST-007 and adds AT-050.

## Amendment, 21 December 2026: no separate fees page

Requested by Ahmad (12:30 UTC "since we have removed the visa(services) concept do we still need this ?"), decided on the card at 12:31 UTC ("Remove page, keep Fees tab").

- Since ADR-053 each country offers one service, so a page listing the breakdown of every service repeated the service's own Fees tab. The `/fees` page and its menu entry are removed.
- The Fees tab of a service version shows the whole breakdown the page showed: each line with its condition, tax included, exempt nationalities, description and account code; the platform line, with its expedited amount, or the reason it does not apply; the standard total and the expedited total ("Not offered" when the version has no expedite line).
- Fee lines, the calculator and the node endpoints are unchanged. `GET /products/fees` stays because the Services list shows each version's standard total from it (A365). SRS 3.13 amends FR-DST-008 and adds AT-104.
