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
