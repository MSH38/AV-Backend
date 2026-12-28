# AV System Development Rules

## CURRENT DEVELOPMENT LANGUAGE AND DEMO IDENTITY

English and left-to-right layout are the current development defaults. Fictional Demo seeds use English; preserve Unicode and Arabic user-provided content. English/Arabic resource dictionaries, language switching, localized formatting and LTR/RTL layouts remain a future dedicated milestone, not a restriction on accepted input.

The centralized authorized Demo operator is Mahmoud Heikal (MH), retaining the existing stable user ID, permissions and Media Server Operator profile label. This owner-authorized data-only update does not authorize visual redesign or changes to production authentication. Preserve historical actor display-name snapshots and immutable presentation files. Compatibility updates must match verified fictional seed values and never translate custom user records.

## UI/UX Source of Truth

- `D:\Workshop\AV-System\Forntend-lovable` is the authoritative visual and interaction reference.
- The native desktop application must replicate the Lovable frontend as exactly as technically possible. Lovable-inspired approximations are not acceptable.
- Do not modify the Lovable frontend without explicit project-owner authorization.
- Do not introduce an independent desktop design system that contradicts Lovable.

## Strict UI Change Policy

- Never redesign, rearrange, or modify approved UI unless explicitly requested by the project owner.
- Backend, database, service, and integration work must not introduce unsolicited UI changes.
- Do not add visible buttons, forms, cards, sections, tabs, dialogs, toolbars, or navigation items without explicit approval.
- Do not remove approved UI elements or change typography, colors, dimensions, spacing, icons, layouts, or component hierarchy without explicit approval.
- If a feature needs a UI element absent from Lovable, implement the underlying service and request approval before adding a visible interface.
- Preserve mandatory security controls, permission prompts, and Demo Mode disclosures. If exact parity conflicts with a required security control, document the difference and request approval for its final design.
- Functional fixes must preserve the approved appearance. Any necessary visual change must be explicitly authorized and verified against Lovable.

## Mandatory Visual Regression Protection

- Every UI-affecting task must include targeted visual verification against the actual Lovable frontend.
- Do not claim visual parity without native-resolution screenshot evidence.
- Builds, automated tests, and navigation-only tests do not establish visual correctness.
- Preserve reviewed screenshots as visual regression references.
- Do not regenerate acceptance baselines merely to hide visual regressions.

These rules apply to all future milestones unless the project owner explicitly authorizes an exception.

## Mandatory Lovable-First Inspection

Before creating, implementing, modifying, fixing, refactoring, or reviewing any UI-related component:

1. Locate the corresponding route in `D:\Workshop\AV-System\Forntend-lovable`.
2. Read the route and its shared components.
3. Inspect the global CSS, Tailwind/design tokens, typography, icons, spacing, dimensions, and responsive breakpoints.
4. Inspect the actual rendered Lovable interface at the affected viewport and interaction state.
5. Compare the existing WPF implementation against that reference before changing code.
6. Implement only the minimum required to reproduce the approved reference.

If the corresponding Lovable reference cannot be located or accessed, stop the affected UI change and report the blocker. Do not guess or substitute another design.

## Strict Design Freeze

The Lovable design is frozen. Do not independently redesign, rearrange, modernize, simplify, or improve navigation, shell structure, typography, colors, icons, spacing, cards, tables, tabs, buttons, dialogs, controls, or responsive layouts. Backend and service work must preserve the approved appearance and must reuse existing Lovable controls. A visible control absent from Lovable requires explicit owner approval.

## Mandatory UI Acceptance Gate

Every UI completion report must identify:

- Lovable source files inspected.
- Desktop components modified.
- Matching viewport comparisons performed and unavailable configurations.
- Before/after screenshot evidence.
- Remaining visual differences.
- Functional and native UI automation results.

Builds, navigation checks, accessibility checks, and passing automation alone do not establish visual fidelity. Never claim exact parity while visible differences remain.

## UI and Backend Separation

Preserve business logic, persistence, security boundaries, and existing operational services independently of the visual layer. If a completed service has no approved Lovable control, preserve the service and report the accessibility conflict instead of adding an unapproved visible interface.

## LOVABLE-FIRST DESIGN CONTRACT — NON-NEGOTIABLE

`D:\Workshop\AV-System\Forntend-lovable` is the single authoritative source for every desktop visual and interaction decision. Before any UI change—feature, bug fix, backend integration, Demo Mode change, refactor, navigation, dialog, control, or styling adjustment—the corresponding Lovable route, imported shared components, global styles/design tokens, and rendered interface must be inspected. Existing WPF code, prior desktop screenshots, and agent preferences are not design references.

Reproduce the original Lovable component hierarchy and computed layout values rather than approximating or preserving a contradictory WPF design. Do not modify Lovable without explicit authorization. Backend implementation does not authorize visible UI changes; if no approved Lovable interface exists, keep the service available through its existing boundaries and request approval before adding a control. Mandatory security controls and Demo disclosures remain enforced, with unavoidable visual exceptions documented for owner approval. Every UI task must include direct rendered comparison evidence; passing builds or automated tests alone is not visual acceptance.
## DESIGN REFERENCE AND OWNER ACCEPTANCE RULE

Before making **ANY** UI-related change, the coding agent MUST inspect the corresponding original implementation in:

`D:\Workshop\AV-System\Forntend-lovable`

This inspection must include the original source code, shared components, styling definitions, and actual rendered interface.

The Lovable frontend is the single source of truth. Existing native desktop code must never override the original Lovable design. The agent is not authorized to reinterpret, simplify, modernize, redesign, or independently improve the approved design.

Backend development and Demo Mode must preserve the approved UI. If the original design cannot be accessed, stop the affected UI work instead of inventing a replacement.

Automated tests, successful builds, route navigation, screenshot generation, and agent-generated acceptance reports do not constitute final visual approval. Only the project owner can approve visual fidelity or intentional design deviations.

If the project owner rejects a visual implementation, its visual acceptance status must remain **Failed** or **Pending**, regardless of automated test results. Do not propagate unapproved visual components across the application.

## END OF RULE

## TYPOGRAPHY REFERENCE RULE

All typography decisions must be derived directly from the original Lovable frontend. Before modifying any text style, inspect the corresponding computed frontend font family, font size, font weight, line height, letter spacing, and text color. Verify the actual resolved native font and rendering quality. Never apply arbitrary global font-size, font-weight, or font-family changes. Approved typography must be preserved during all future backend and UI development.

### OWNER-APPROVED WEIGHT EXCEPTION

The project owner explicitly approved the readability adjustment for the Overview and shared shell typography: regular 400 targets 450, medium 500 targets 550, navigation 550 targets 600, and semibold 600 targets 650. Panel headings at 750, page titles at 800, and existing bold weights remain unchanged. The exact 450 face is unavailable in the bundled Manrope assets, so the shared typography resolver uses the nearest compatible bundled Manrope 500 face. This exception does not authorize any other independent visual change.

## APPROVED UI BASELINE — FROZEN

The Overview page, shared application shell, header, sidebar, and approved typography configuration at commit `42f2634` have been personally inspected and approved by the project owner. These approved components must not be visually modified without explicit owner authorization.

This restriction applies to backend implementation, feature development, database changes, API integration, bug fixes, refactoring, performance improvements, Demo Mode changes, production integrations, automated maintenance, and UI implementation tasks affecting other pages.

Before modifying **ANY** UI-related component, inspect its corresponding original implementation in:

`D:\Workshop\AV-System\Forntend-lovable`

The original frontend is the authoritative source of truth. Never substitute an independent design, approximate the original layout, or use the current desktop implementation as a replacement design reference.

Approved owner-specific typography exceptions take precedence over the corresponding original typography values only within their documented scope. Do not extend page-specific exceptions to unrelated pages without authorization.

If shared component changes could affect the approved Overview, isolate the changes or use existing approved resources without modifying their rendered behavior. Every future UI-related task must verify that the frozen Overview remains visually unchanged. Passing automated tests does not constitute owner visual approval. Only the project owner can approve new visual baselines or intentional design deviations.

## END OF APPROVED UI BASELINE RULE

## OWNER-AUTHORIZED EVENTS EXCEPTIONS

The project owner explicitly authorized two Events-page exceptions to the Lovable reference:

1. Keep the Events search input and status filter on one compact horizontal row, with the event count right-aligned. This exception overrides the current Lovable Events toolbar wrapping behavior only on the native Events listing.
2. Remove the native Events `Create event` button and Create Event dialog from the accessible desktop interface. Official event creation remains owned by the main Technite website; preserve the underlying event provider and operating services.

These exceptions apply only to the Events listing and do not authorize changes to the Overview, shared shell, typography, other pages, or the Lovable frontend.

## CURRENT UI WORK RULE

### OWNER-AUTHORIZED DEVICES MANAGEMENT EXTENSIONS

Media Server removal supersedes the Demo Media Server exclusion below. Authorized fictional assignments use a warning and a separate final dialog with acknowledgement and exact DELETE entry, danger Close/actions, 12 DIP action gaps and the existing 16 DIP footer spacing. Use separate permission, revalidation and audited removal without promoting another device. Live or unverifiable authority and trust remain fail-closed.

Authorized Demo device cards may show an icon-only danger Delete device action and a danger-close confirmation with 12 DIP action spacing. Removal is event-scoped and audited, preserves historical records, and cannot remove a Media Server or live trusted peer. Discovery may expose bounded D1 hints; isolated Demo discovery is loopback-only, and authorization and TLS identity verification remain separate from advertisements.

Devices registration and settings saves may show non-blocking upper-right success and error notifications. Success requires persisted local configuration and audit; registration does not imply pairing. Failed saves leave the editor open. Acceptance runs must use a separate Demo settings override and owner review must use the preserved owner store.

Pair device may open an isolated Demo registration form, and Other device Settings may show a custom role name, description, and monitoring checkboxes. Configuration does not pair a device or grant operational capabilities. Only local Demo monitoring display preferences are supported; all other capability delegation stays unavailable pending an authenticated policy and compatible pairing protocol.

Device Management Settings may use the existing text field and dropdown templates for display name, canonical device role, and event hall. Confirm role or hall changes in the existing danger-close modal. Local Demo settings and audit records are isolated from trusted devices; existing Manage devices controls rename, and role/hall changes require separate permissions with no new role grants. Production remains read-only until authenticated authorization and supported mutation services exist.

Devices resource fills use the owner-approved bright green, amber, red and slate palette on 8 DIP tracks. Devices cards and Manage Device Overview may show separate semantic LAN and Internet indicators. Only gated Demo may display labeled fictional connectivity; adapter link does not prove peer reachability, and Internet results do not control LAN operations. The optional per-workstation TECHNITE_CONNECTIVITY_PROBE setting points to a trusted external HTTPS endpoint that returns 204; it does not check the Technite API or grant authorization.

Devices may show CPU/RAM/disk utilization bars, structured monitoring and operational sections, and teal active management tabs. Resource severity uses centralized thresholds and does not imply connectivity, trust, or presentation readiness. Deterministic example measurements are permitted only as explicitly labeled simulated telemetry in gated Demo.

Preserve the Lovable Devices cards, diagnostics, typography and responsive layout. Devices may add a header Pair device action, a Hall filter beside search and Refresh health, and an adjacent Manage device action. Use the existing in-app modal and danger Close for Device Management with Overview, Remote access, Files and Settings tabs. Pairing, remote access, transfers and device changes require existing identity and scope authorization; missing services must remain unavailable, and Demo records must not authorize live device operations.

### OWNER-AUTHORIZED SPEAKERS DIRECT ACTIONS

Speaker cards replace Select speaker with side-by-side Edit agenda and Open presentations secondary actions inside the existing padded body. Use existing 32px Lovable buttons and 16px calendar/files icons, with an 8px gap and wrapping only when needed. Preserve card geometry, typography, badges, and all other approved styling. The speaker name opens existing Speaker Details. A single applicable authorized talk opens the existing Agenda editor or talk-specific presentation history directly; multiple talks use a compact existing-style modal grouped by day and sorted chronologically. This exception is limited to these Speakers interactions and does not authorize any other redesign.

### OWNER-AUTHORIZED PRESENTATIONS EXCEPTIONS

Explicit default selections display compact Set by and selection-time text below the existing Current default badge and within the selected version's existing Details information section. Use the selector recorded in the current default-selection audit, independently of approval identity; historical unknown actors show Unavailable and automatic fallback shows Automatically selected. Keep IDs internal. Extend the existing PresentationDefaultSelected audit atomically with the selection, preserving all history. Promote Version reuses the approved danger X and safe dismissal while retaining the 12 DIP button gap, 16 DIP above-row spacing, 32 DIP heights and existing Cancel/Confirm styling. No other Version History layout or page redesign is authorized.

Promote Version confirmation only: use exactly 12 DIP between Cancel and Confirm, with the existing modal footer providing 16 DIP above the row. Preserve button sizing, styling, alignment, and both callbacks; this does not alter spacing in other dialogs.

Version Details is an owner-authorized operator-facing review dialog: header with filename, format/size, and danger X; divided Presentation information, Validation status, Review information, and Review actions sections; no visible technical IDs, hashes, raw import sources, fixture descriptions, or technical upload notes. Keep those internally without deleting provenance. Display verified uploader identities or Unavailable, preserve all associated speakers, and show persisted reviewer name, decision time, and review note/reason. Use a horizontal neutral eye/Open for review, success-green check/Approve, danger-red X/Reject row with existing 32 DIP controls, 8 DIP gaps and 16 DIP above. Use the current authorized operator identity (clearly marked for Demo), never a hardcoded reviewer. Refresh the selected version and its review badges only after a successful save, preserve append-only audit records, and retain all antivirus, integrity, authorization, active/default and synchronization boundaries. This refinement supersedes the earlier visible-technical-metadata requirement for Version Details only; do not alter Version History layout or other pages.

Final Version History cleanup supersedes the earlier footer-Close exception: only the top-right danger X remains visible, with Escape and safe dismissal preserved. Main rows omit hashes, successful integrity-review messages, raw import sources, and notes; complete technical metadata remains in View details and all integrity/security checks remain enforced. Keep one current-default badge in the default column, use 12 DIP structural spacing above action strips and existing 8 DIP horizontal gaps. Suppress only the history ScrollViewer's default dotted container focus adorner; retain keyboard scrolling and legitimate interactive-control focus indicators. Preserve the current modal width, typography, colors, responsive layout, and lifecycle behavior.

Version History uses a full-width horizontal action strip per version: primary teal Open presentation, neutral View details, and teal-outline Set as default (or the current-default badge). Actions wrap to at most two rows at supported window widths. Eligibility descriptions remain outside the button group. Metadata retains four columns at desktop widths and reflows into two columns below 640px of history-body width to prevent clipping. The history modal may be wider and retains a scrollable body and pinned footer. Its existing top-right Close and an additional footer Close use the Lovable destructive token with white text/icons and the same safe dismissal guard. These owner-authorized exceptions are limited to Version History; preserve shared shell, typography, other dialogs, and lifecycle behavior.

Version History may expose an explicit Open presentation secondary action on every immutable version row, including historical and non-default versions. Keep the existing four-column table and scrollable modal design. Unavailable opening actions must show their actual safety restriction. Opening uses the existing verified read-only review copy and must remain separate from approval and explicit default promotion.

Presentations uses one compact horizontal toolbar at desktop widths: search, file type, hall, day, and session. It wraps at smaller widths. Preserve the header upload button. Group the existing Lovable table by conference day and session, show each session's hall and scheduled time range, and include talk time in the speaker/presentation cell. These exceptions do not change other pages or shared styles.

### OWNER-AUTHORIZED AGENDA MODAL EXCEPTION

Add Speaker and Edit Agenda share a centered, light-theme, left-to-right in-app modal. The owner authorizes the custom hierarchy for these dialogs only: header with close icon, segmented New/Existing Speaker modes, Speaker information, Agenda assignment with read-only Event and paired Day/Hall and Start/End fields, full-width Session, calculated duration and optional Notes, and a pinned footer with Cancel on the left and Save locally only / Save & Sync Online on the right. Use Lovable dialog and field styling, preserve Demo isolation, and do not apply this exception to the Agenda listing or shared shell. The former native window was rejected; visual acceptance requires owner review.

Lovable frontend is the mandatory visual reference. Before any UI work, inspect the matching Lovable page first. Do not change approved UI unless explicitly requested. Overview is frozen and must not be altered. Events is already approved and should not be altered except by explicit request.
