# AV System Development Rules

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

### OWNER-AUTHORIZED PRESENTATIONS EXCEPTIONS

Presentations uses one compact horizontal toolbar at desktop widths: search, file type, hall, day, and session. It wraps at smaller widths. Preserve the header upload button. Group the existing Lovable table by conference day and session, show each session's hall and scheduled time range, and include talk time in the speaker/presentation cell. These exceptions do not change other pages or shared styles.

### OWNER-AUTHORIZED AGENDA MODAL EXCEPTION

Add Speaker and Edit Agenda share a centered, light-theme, left-to-right in-app modal. The owner authorizes the custom hierarchy for these dialogs only: header with close icon, segmented New/Existing Speaker modes, Speaker information, Agenda assignment with read-only Event and paired Day/Hall and Start/End fields, full-width Session, calculated duration and optional Notes, and a pinned footer with Cancel on the left and Save locally only / Save & Sync Online on the right. Use Lovable dialog and field styling, preserve Demo isolation, and do not apply this exception to the Agenda listing or shared shell. The former native window was rejected; visual acceptance requires owner review.

Lovable frontend is the mandatory visual reference. Before any UI work, inspect the matching Lovable page first. Do not change approved UI unless explicitly requested. Overview is frozen and must not be altered. Events is already approved and should not be altered except by explicit request.
