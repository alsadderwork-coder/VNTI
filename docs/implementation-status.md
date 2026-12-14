# VNTI Implementation Status

Updated: 14 December 2026

| Milestone | Status | Notes |
|---|---|---|
| M0a Discovery and architecture | Approved by Ahmad (14 December 2026) | Documentation fix pass done; SRS v1.3 draft awaits approval |
| M0b-1 Foundation skeleton | In review | Solution skeleton, persistence and migrations, audit chain, CountryContext isolation tests, token service spike, federation envelope spike. Results: `architecture/m0b-spike-results.md` |
| M0b-2 Federation transport and platform plumbing | Not started | See `architecture/m0b-spike-results.md` section 4 |
| M1 to M8 | Not started | Need Ahmad's approval to start |

Assumed answers (review questions 2, 4, 5, 7 and 8, recommended answers not objected to): MFA and OIDC deferral recorded in the SRS; onboarding activation is mobile-only; wallet issuance with OpenID4VCI and HAIP sized for M5 and decided by end of M2; carrier check feeds an existing board or no-board system where one exists, fallback set per destination; platform fee as a fee line inside each destination's payment order, subject to treasury agreement.

The AMAN assessment (`docs/aman-reference`) is kept in the project folder, not in this public repository (Ahmad, 14 December 2026). No AMAN code has been copied.
