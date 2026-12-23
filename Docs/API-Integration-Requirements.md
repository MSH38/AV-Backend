# Technite AV System — API Integration Requirements

**Revision:** 2026-12-20 | **Status:** proposed contract; no production endpoints verified

Omar Nafea has not delivered the real Technite website APIs or a real response. Development may use clearly labelled static dummy data only. Dummy data must not be represented as production integration.

## Required stable identifiers

Event ID, Speaker ID, Talk ID, Hall ID, and Session ID are required. Talk is the presentation assignment key. A speaker upload link must require selection of an authorized talk and must support multiple speakers for one talk.

## Proposed contract groups

| Group | Required behavior | Status |
|---|---|---|
| Event/agenda read | Events, halls, sessions, talks, speakers, dates, timezone, assignments | Proposed; endpoint/schema TBD |
| Upload authorization | Scoped event/talk authorization with expiry and actor identity | Proposed; security contract TBD |
| Version lifecycle | Initiate, upload/stage, validate/scan, finalize immutable version, select default | Proposed; no implementation claim |
| Synchronization | Manifest, signed object access, target assignment, progress, verification, retry | Proposed; LAN protocol TBD |
| Reconciliation | Late uploads, agenda/hall changes, offline operations, conflicts | Proposed; policy TBD |
| Audit/readiness | Evidence, blocker/warning scope, acknowledgements, escalation | Proposed; schema TBD |

The API must not claim a version is ready from upload completion alone. It must expose validation, scan, hash, target verification, and readiness states separately. Production endpoints, authentication claims, rate limits, file limits, supported formats/codecs, webhook behavior, and error codes remain TBD.

## Static-data gate

### Agenda speaker changes: website contract still needed

The desktop needs authorized speaker search and lookup, speaker creation or existing-identity resolution,
talk lookup by event/day/hall/session, and submission of a talk-speaker assignment for review.
Confirm which profile fields may be written and whether a local talk addition may ever create an official talk.
Requests need a stable operation ID, base agenda revision, actor and event/hall scope, provisional IDs,
and the requested changes. Reconciliation needs lookup by operation ID after an ambiguous submission.
The website must distinguish accepted, pending review, conflicting revision, invalid input, unauthorized,
and retryable outcomes. Only confirmed acceptance with authoritative IDs and revision can finalize a change.
No URL, authentication scheme, response shape, or availability is assumed. Demo pending operations are local only.

Static fixtures must carry an explicit demo/test designation and remain behind the existing demo/static-data boundary. They may demonstrate UI flows but cannot establish backend integration, production authentication, antivirus, transfer, or hardware acceptance.
