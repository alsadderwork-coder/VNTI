# ADR-055: Attribute rules on top of roles (staff and integration clients) and an AMAN-style risk matrix builder

Status: Accepted for implementation (Ahmad, 17 December 2026, 15:19 UTC)
Date: 17 December 2026
Deciders: Ahmad (product owner and architect)
Amends: ADR-039 (roles and exceptions), ADR-047 (integration clients), ADR-049 decision 5 (risk matrix)

## Context

Ahmad (15:19 UTC):

> "Now make sure the system is using RBac/Abac for everything including the integration client
> You can check how aman user permissions work for your reference
> Also don't forget the dynamic risk matrix builder like aman must be there"

What VNTI had before this ADR (checked in the code on trunk 104ac98):

- Role-based access on every endpoint. Each MVC action carries `RequiredPermission` or is explicitly anonymous, and the architecture test fails on any action without one. Roles are editable (ADR-039). A person can also get time-bound grants or denials of single permissions, with a reason.
- Integration clients (ADR-047) hold single permissions, a list of networks, a TOTP key, and need a second administrator's approval. Each call made with their token is checked again against status and networks.
- The risk matrix (ADR-049) was a fixed 5 by 5 grid with score bands. Each criterion scored one axis. It was edited inside the Country settings page.

What AMAN does (from the read-only assessment, `docs/aman-reference/` in the master folder, and the 15 December reading of its roles screens):

- A user holds one or more user contexts. A context has a scope (system or port), roles, extra permissions, permission overrides with a start, an end and a reason, and a maximum approval risk.
- An integration client holds integration permissions, has a TOTP key and an activation status.
- The risk matrix has a configurable size (3 by default) with named likelihood and severity steps and colour thresholds. Each criterion is placed on a likelihood and severity cell and carries a category and English and Arabic messages. The case takes the worst matched criterion. An officer's maximum approval risk gates the actions they may take.

Gaps, then: no attribute beyond the role (period, network, risk ceiling); one role per person; integration clients without roles or a period; a risk matrix without painted cells, without criteria placed on a cell and without a builder of its own.

## Decision

1. **Attribute rules on a staff account (ABAC on top of RBAC).** New table `account_access` (Node migration 0035), at most one row per account:
   - **Extra roles**, held on top of the main role. Their permissions join the token at the next sign-in, and they count for the role a workflow task needs. The administrator role is never an extra role.
   - **Networks**: IP addresses or CIDR ranges the person may work from. Empty means any network.
   - **Access period**: from and until.
   - **Highest risk the person may grant** (AMAN's maximum approval risk): low, medium, high, critical or no limit.

   Nobody sets their own rules. Every change records who made it and why, and is audited.

2. **Where the rules are checked.**
   - Sign-in: the period and the networks, after the password is checked so that a guesser learns nothing.
   - Refresh: the period. A refusal also revokes the refresh family.
   - Every request on the node: the period and the networks, in the same guard that already checked integration clients. A refusal answers 403 and is audited as `abac.denied`.
   - Every grant: a grant of a case whose risk level is above the person's limit is refused (403, `risk-above-limit`, audited). Refusing and asking for information stay open to the person. A new `release` action lets the person hand the case back to the queue, so that someone allowed to grant it can claim it.

3. **The browser's address reaches the node.** The portal's server-side session layer (`@vnti/bff`) now adds `X-Forwarded-For` with the browser's address to every API call made for a page request, not only to sign-in. The node trusts the header only from `ForwardedHeaders:TrustedNetworks`, as before.

4. **Integration clients: roles and an access period.**
   - An outside system may hold roles as well as single permissions. Its token carries its own permissions plus, from each role, only the permissions an outside system may hold. These are read when the token is issued.
   - A member country keeps the exchange permissions only; roles are refused for it.
   - Every client may have an access period. Outside it no token is issued and every call with an earlier token is refused.
   - A change of roles or period is a change of the grant, so it needs a second administrator's approval again, like a change of permissions or networks.

5. **Risk matrix builder, after AMAN.** The country's matrix, still in the versioned country settings and activated by a second administrator, gains:
   - a size of 3, 4 or 5 a side;
   - names for the likelihood and severity steps;
   - a level painted on each cell, which wins over the bands when set. Validation refuses a cell that is lower than a less risky cell next to it;
   - criteria placed on a cell (likelihood and severity, AMAN's placement), as well as the existing one-axis criteria, each with a category and an officer message in English and Arabic;
   - a choice of how matched criteria combine: highest likelihood by highest severity (as before), or the worst single criterion (AMAN).

   A new page, **Risk matrix**, in the government portal (permission `settings.manage`), shows the heat grid. A click paints a cell, or places the chosen criterion on it. The page has the criteria builder and a **live test** that runs the unsaved matrix against sample facts (`POST /settings/risk/test`, nothing stored). Saving writes the newest settings draft, or a new draft made from the settings in force. The Country settings page keeps the same editor.

   ADR-049's rules stand: the level stays in the country and never causes an automatic refusal.

## Consequences

- Access is now role plus attributes everywhere a person or a client calls the node. The architecture test still guarantees a permission on every action.
- One extra primary-key read per authenticated request on the node, for the period and network check. It replaces nothing: integration-client calls already made one.
- A role change also changes what an outside system holding that role gets, from its next token. The role change is audited and needs `roles.manage`, but it does not pass the client's own second approval (assumption A228).
- The home service keeps roles and exceptions without attribute rules. Since ADR-052 its staff work through node accounts, where the rules apply (O28).

## Not in this change (open item O30)

- Machine callbacks still prove themselves with a per-adapter HMAC signature, not an integration client's token: payment webhooks, identity provider results, national ETA revocations and movement feeds. Payment and identity providers use their own fixed webhook schemes. A national border system, AMAN for example, could move to an integration-client token with a movement permission when a country asks for it.
- AMAN's port scope has no counterpart: VNTI has no border post entity. A country that wants per-post access would need one first.
