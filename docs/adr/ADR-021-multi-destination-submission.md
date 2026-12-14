# ADR-021: Multi-destination submission

Status: Accepted by Ahmad (SRS v1.2, 14 December 2026); baseline approval pending
Date: 14 December 2026
Deciders: Ahmad (product owner and architect)

## Context

Ahmad positioned VNTI as a shared multi-country authorisation, similar in concept to the APEC Business Travel Card, where one home application reaches several economies. SRS 1.1 required separate applications per destination (2.3, 2.4) and deferred a multi-destination basket to P1 (FR-APP-015).

## Decision

The traveller may select several destinations in one submission (FR-APP-015, now P0). The Hub creates one draft and one Submission Package per destination and sends each to that destination's node through the Gateway. Each node creates its own application, payment order, workflow instance, decision and authorisation. The Hub keeps a submission group id only for the traveller's view; nodes never see the group or the other destinations selected.

## Consequences

SRS 2.4 ownership rules hold unchanged. A refusal or delay in one destination has no effect on others. Payment UX must handle several payment orders, possibly to different providers and currencies. Telling a destination which other destinations were selected would need its own legal basis, so it is not done.

## Alternatives considered

One joint application with one decision and fee: rejected, conflicts with SRS 2.4 and with each country's authority. Separate applications only (SRS 1.1): rejected by Ahmad's positioning.
