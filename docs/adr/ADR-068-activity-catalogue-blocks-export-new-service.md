# ADR-068: Activity catalogue, one-off blocks, workflow export with dependencies, new workflow and new service

Status: Accepted for implementation (Ahmad, 19 December 2026 09:09 UTC, officer portal walkthrough items 28 to 31). Details are assumptions A310 to A318.
Date: 19 December 2026
Reverses: decision D3 of the AMAN alignment plan of 15 December 2026 (activities only in code), as recorded in ADR-038
Amends: ADR-038 (blocks, export), ADR-059 (forms used by activities)

## Context

AMAN keeps a catalogue of activities that administrators manage, groups them into activity blocks, and exports a workflow with everything it depends on. VNTI had activities only in code, blocks by reference only, an export without activities or forms, and a raw JSON editor for new services.

## Decision

1. Item 28: an Activities page lists the catalogue. Built-in activities (screening, SLTD, chip verification, identity evidence, financial evidence, payment, destination identity, issuer consultation, risk assessment, card issuance, officer review, information request) are Operational entries whose behaviour stays in code, keyed by code. A country adds activities of four categories: HTTP (a named connection of ADR-067, never an inline secret), Notification, Document (asks the traveller for named documents) and Additional information (asks a question, optionally naming a form). Each has an upper-case code, English and Arabic name and description, icon, colour, where it applies and whether it runs by itself. Versions are drafts until a second supervisor publishes them; a published version never changes; a service version copies the published configuration in when it is submitted.
2. A Document or Additional information activity becomes a `requestInformation` step: the case goes to Information requested, the traveller answers through their home service, and the run waits for the answer or the reply period. No answer in time records Failed and goes on; it never refuses.
3. Item 29: the Reusable blocks page shows each block with its default flow. A block step may hold a one-off copy of a block's steps (`inline`), edited only in that workflow and checked like a block.
4. Item 30: "New workflow" starts a new version of a service with a blank workflow (one officer review and the end; a run starts at the first step, so there is no separate start node). The designer shows the default flow bar (the expected path as activity icons). Export format version 2 has AMAN's shape (`formatVersion`, `exportedOnUtc`, `roots`, `activities`, `activityBlocks`, `workflows`) plus the forms the workflows use; import creates forms, then activities, then blocks, then services; for a code that already exists the importer chooses skip, import as a new draft version, or rename (a form has no versions, so importing replaces it). Version 1 files are refused with a message to export again.
5. Item 31: "New service" is a guided form (code, name, description, start blank or copy an existing service, validity, longest stay, entries, payment and fee, first approval). The JSON editor is gone from the Services page; content, fees and documents are edited in the service editor and the workflow in the designer.

## Consequences

- Node migration 0049.
- Country lookups are not part of the export; the importing country keeps its own lists.
