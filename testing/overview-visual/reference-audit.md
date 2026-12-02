# Reference provenance audit

Status: partially completed, not visually verified. No UI modifications made during this audit.

## What was actually used previously

The prior turn inspected the existing WPF implementation in [MainWindow.xaml](../../src/AVSystem.Desktop/MainWindow.xaml), [ShellViewModel.cs](../../src/AVSystem.Desktop/ViewModels/ShellViewModel.cs), the desktop project/resource declaration, and [Database-and-Architecture.md](../../Docs/Database-and-Architecture.md). It found three PNG logo assets. It did not inspect independent HTML/CSS/React design files or visually inspect those original logo files with an image viewer. Existing WPF edits were already in the dirty worktree when that turn began. There is no evidence establishing how their original author chose the values.

No values were extracted from an independent reference in that turn. The design cannot be described as copied or pixel-accurate; it is an unverified approximation. Claims that the agent implemented those pre-existing changes were incorrect.

The architecture document describes storage, services, workflows, and technology. It is not a visual design specification.

## Expanded search results

Searched the backend repository including hidden non-build files, Git history for design-file extensions, and sibling project directories under `D:/Workshop/AV-System`. Excluded generated dependency/build directories from source discovery, then inspected candidate build directories specifically.

### Candidate A: Forntend-lovable

- [Overview source](../../../Forntend-lovable/src/components/operations/overview.tsx): full matching dashboard hierarchy, real SVG icon component names, cards, timer, Up next, device rows, outputs, alerts, activity.
- [Shell source](../../../Forntend-lovable/src/components/operations/shell.tsx): sidebar, branding assets, navbar, controls, collapsed state, footer.
- [Styles](../../../Forntend-lovable/src/styles.css): spacing, typography, OKLCH colors, borders, shadows, responsive overrides.
- [Root route](../../../Forntend-lovable/src/routes/__root.tsx): Google Fonts Manrope stylesheet with weights 400, 500, 600, 650, 700, 750, 800.
- [Provider](../../../Forntend-lovable/src/components/operations/provider.tsx): prototype state, including event selection and initial timer 754 seconds.
- [Assets](../../../Forntend-lovable/src/assets/): technite-full-logo.png, technite-compact-logo.png, technite-symbol.png.
- Existing `.output` and `dist` runnable build artifacts; the `.output` build is a Cloudflare worker, not a Node listening server.

Strong candidate because navigation, wording, event identity, speaker, and dashboard sections correspond to WPF. This is an inference, not confirmation of user intent.

### Candidate B: frontend-codex

- [App](../../../frontend-codex/src/App.tsx) and [styles](../../../frontend-codex/src/index.css).
- Different dashboard: 256px sidebar, 80px navbar, Inter/system font stack, different event/speaker content, different cards, primary-brand logo on white.
- [Brand assets](../../../frontend-codex/public/brand/): primary and compact Technite logos.

### Additional original branding

[Shared Docs](../../../Docs/): Techine Final Logo-02.png, Techine Final Logo-03.png; Logos folder containing primary, dark-background, transparent, and icon-only marks. No standalone local font files or original standalone dashboard screenshot were found in the source search.

## Source values extracted NOW (not during the previous turn)

Values below are from candidate A's current CSS source, including later overrides. They are not all verified computed measurements of the existing built artifact.

| Property | Candidate A source | Current WPF source |
|---|---|---|
| Typography | Manrope, base 13px; CSS line-height and variable weights | Segoe UI, base 13 DIP; different line-height/weights |
| Sidebar | 226px; collapsed 72px | 226 DIP; no collapse control |
| Navbar | 66px high, horizontal padding 30px, gap 20px | 66 DIP high, horizontal padding 30 DIP; fewer controls |
| Sidebar background | oklch(0.205 0.033 276) | #0B1B2E |
| Primary | oklch(0.43 0.075 210) | #17616C |
| Foreground | oklch(0.25 0.027 265) | #111023 |
| Active navigation | Sidebar-accent background, 3px primary inset, 5px radius | Orange background and orange border, 6 DIP radius |
| Navigation type/icon | 12px, weight 550, Lucide SVG 17px | 13 DIP SemiBold, paths at 16 DIP |
| Navigation row | minimum 38px, padding 10px 13px, margin 2px 12px, gap 11px | fixed 32 DIP button, padding 13,9, margin 12,2 |
| Brand | 80px high white area, 18px bottom margin, 15px horizontal padding, image height 78px | 92 DIP dark area, image 195 by 78 DIP |
| Heading | 25px/1.35, weight 800, description 12px | 25 DIP ExtraBold, WPF default line-height |
| Main content | 26px 30px 20px, maximum 1800px; top becomes 20px when width >1000px and height <=950px | 30,26,30,24 margin, no matching height override |
| Event strip | 18px 20px padding, 3px primary left border, other borders token; compact override 14px 18px | padding 18,15; all borders primary |
| Summary grid | 4 columns, 15px gap; compact vertical padding 12px | effectively 12 DIP gaps, different card padding |
| Control grid | 1.55fr / minmax(285px,1fr), 18px gap, compact override 15px | 1.55* / 1*, 18 DIP gap |
| Lower grid | 1.1fr / .95fr / .95fr, 18px gap | three equal columns, 12 DIP gaps |
| Timer digits | 62px, weight 750, line-height 1.25 | 58 DIP ExtraBold |
| Panel border/radius/shadow | 1px token border, 8px radius, 0 2px 5px low-opacity shadow | 1 DIP border, 8 DIP radius; buttons have separately added shadows |

Do not copy only the top of the stylesheet: breakpoints at 1600, 1250, 1000, 720px and a later <=950px height override change the result.

## Rendering evidence

A read-only adapter [reference-host.mjs](./reference-host.mjs) served candidate A's existing independent `.output` build. [reference-candidate-lovable.png](./reference-candidate-lovable.png) is an actual browser screenshot of that independent build, not of WPF. Manrope and image loading were awaited; timer was frozen at its initial 12:34 using Playwright clock controls.

This is only an exploratory candidate screenshot. The integrated browser reported an inner viewport of 1024x768 despite the 1360x820 screenshot canvas request. It must NOT be used to calculate a supposedly matched 1360x820 comparison. A proper capture must resolve this viewport mismatch first. The source tree and existing build may also differ and must be reconciled before declaring a baseline authoritative.

No new WPF capture, paired comparison, or pixel-difference calculation has been performed during this audit. Historical implementation-final.png is never an original reference.

## Meaningful discrepancies already established

- Wrong font family and weights; unmeasured line-height and text rendering differences.
- Wrong sidebar and active-item colors; different badge shapes, row heights, icon sizes, and heading letter-spacing.
- Wrong logo asset/background treatment and brand block height.
- Missing collapse control and different bottom operator profile layout.
- Navbar lacks reference event/hall selectors, network icon/button, notification bell, help control, and matching profile treatment.
- Overview lacks Up next and footer; live panel omits icons/dividers and changes button labels.
- Status pills stretch across panel headings in WPF rather than remaining compact and right-aligned.
- Timer has different digit size, badge tone, header border, progress treatment, button styling, and no stop button.
- Device rows and Connected pills differ; OBS preview scene/last-update/details missing; output section details/dividers missing.
- Incorrect grid proportions, gaps, spacing, header borders, and compact-height behavior.
- WPF navigation changes title/selection while continuing to display Overview; bindings alone are not functional regression evidence.
- Existing event/stat/speaker strings in WPF are hardcoded; they are not proof of production data integration. This pre-existing issue was not changed during the audit.

## Outstanding requirement

Two different reference designs exist. The user has been asked to identify the authoritative one. No additional assets need to be supplied if either existing frontend is the intended reference. If neither is correct, supply the exact project path/URL or an original unscaled Overview PNG covering sidebar/navbar, plus the original logo/icon/font files and viewport/Windows scaling/browser zoom information. Additional screenshots are needed for any required collapsed, hover, dropdown, or responsive state not represented in source.

After reference selection: render the selected current source, record actual CSS viewport/DPR/zoom; launch WPF; use per-monitor-DPI-aware Windows capture and UI Automation to obtain a client-only image at matching physical dimensions and scale (excluding OS chrome); capture matched state, create side-by-side and unmasked strict pixel diff with the denominator/formula recorded, inspect discrepancies, correct only scoped UI, and recapture after each correction. Visual verification remains incomplete until those steps are performed.
