# Potential member countries page: content and data contract

Owner of content: research thread "Build potential countries management page". Owner of the screen: the code thread.
Data file: `potential-countries.json` (same folder). Copy it into the application as a static asset; the page reads it at build or load time. No API, no database.

Public content: the repository is public, so the file holds published research only. It contains no revenue projections, named contacts or engagement strategy, and no VNTI amounts in the pricing section (fee model and published benchmark fees only). Keep it that way when editing.

## Where it goes

A menu item on the login page, "Potential countries", opening a page that does not require sign-in. One page, four sections in this order.

## Page copy

Title: Potential member countries

Subtitle: Research on candidate VNTI member countries by region, the agreements that support a deployment, and how VNTI compares with existing trusted-traveller programmes. As of 15 December 2026.

Status banner (always visible): Research for management review. Not a government commitment or agreement. Every country decides its own eligibility, screening, approval, validity, revocation and entry decision.

### Section 1: Overview (infographic)

- KPI tiles: countries assessed (count of `countries`), Tier 1 count, agreements tracked (count of `agreements`), programmes benchmarked (count of `benchmark.programmes` minus VNTI).
- Bar chart: `countries[].score.total` out of 35, grouped or coloured by `researchGroup`, sorted descending. Every country has a total. Countries with `researchDepth: "screening"` (Arab States, Central Asia) show a "Screening" badge next to the bar; `"full"` means the complete Africa and Caribbean assessment.
- Region cards: one per `meta.researchGroups`, showing number of countries, the top-scored country, and Tier 1 names.
- Key findings: `keyFindings` as a short list.

### Section 2: Countries (table with details)

- Tabs or filter chips by `researchGroup` (Africa, Caribbean, Arab States, Central Asia), plus filters for `tier` and `score.propositionType`.
- Table columns: Country, Sub-region, Blocs, Score /35, Without D2 /30, Proposition, Tier, Research depth.
- Row expands to a detail panel:
  - Score breakdown D1 to D7 (`scoringDimensions` gives names and level text); show `lowConfidence` dims with an asterisk and the `justification` text.
  - Profile fields (`profile.*`): Visa position with neighbours, Data-sharing participation, Immigration authority, Ministry for immigration, Ministry for internal security, Technology providers, Biometrics, National digital ID, Electronic border systems, Data protection law, Passenger traffic. Show `finding`, then the `confidence` letters and `sources` as links.
  - `conclusions` (text starts with [C]).
- Legend for labels and confidence from `meta.evidenceLabels` and `meta.confidence`; proposition types from `meta.propositionTypes`.

### Section 3: Supporting agreements

- Table from `agreements`: Name, Region, Participants, Status, Relevance to VNTI (`relevanceToVnti`), How it supports VNTI (`howItSupportsVnti`), Confidence, Sources.
- Group by `category`. The police and security group must carry the heading text exactly as in the data: "Police and security intelligence (not a legal basis for VNTI)".
- Relevance chip colours: Direct (strong), Partner, Precedent, Indirect, Constraint, Context, Not in force (muted).

### Section 4: Benchmark

- Card per programme from `benchmark.programmes`: operator, model, countries, eligibility, scale, fee, validity, benefit, visa effect, decisions, data model, credential, sources, confidence. VNTI's card is marked "Proposed, in development".
- Comparison matrix from `benchmark.featureMatrix`: rows are features, columns are programmes in the order of `benchmark.programmes`.

### Footer

Caveats from `meta.caveats`. Sources: all links are in the data next to each claim.

## Rendering rules

- Text fields may contain Markdown links `[title](url)`; render as links that open in a new tab. Strip other Markdown.
- Never show a combined "safety" or "trust" score for travellers; the scores here are country market scores.
- Do not hard-code country lists; read everything from the file so new regions appear without code changes.

## Versions

- 1.0 (15 Dec 2026): Africa and Caribbean (18 countries, full model), agreements from the existing assessment, benchmark of 6 programmes plus VNTI.
- 2.2 (16 Dec 2026): pricing section (fee model, principles, benchmark fees). No VNTI amounts.
- 2.1 (15 Dec 2026): VNTI benchmark eligibility updated for ADR-034 (non-member first-time visitors may apply, destination-verified at lower assurance).
- 2.0 (15 Dec 2026): Arab States (UAE, Saudi Arabia, Qatar, Bahrain, Kuwait, Oman, Jordan, Egypt, Morocco) and Central Asia (Kazakhstan, Uzbekistan, Kyrgyzstan, Tajikistan, Turkmenistan) at screening depth, same fields; 10 agreements added (GCC one-stop pilot, GCC unified visa, GCC ID-card travel, Global Entry partnerships, CBP Abu Dhabi, PKD membership, CIS, EAEU, Central Asia single visa, Kazakhstan QazETA). Profile fields not researched for a country carry the text "Not researched in this pass" with label [U]: show them muted.

## Pricing section (added v2.2)

Section 5, after Benchmark: "Pricing". Read `pricing`.
- Banner: `pricing.status`.
- Fee model table from `pricing.feeModel` (Line, Set by, Paid to, Notes).
- Revenue from governments: `pricing.governmentRevenue` as a list.
- Principles: `pricing.principles`.
- Benchmark fees table from `pricing.benchmarkFees` (Programme, Fee, Validity, Per year, Source link, Confidence), plus a simple bar of per-year cost where numeric.
