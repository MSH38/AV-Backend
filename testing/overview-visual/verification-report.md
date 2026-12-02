# Lovable-to-WPF visual verification

Status: implemented and independently compared; **not pixel-perfect and not full visual parity**. The remaining differences are quantified below, not hidden by tolerance or masks. This report supersedes the earlier reference-unavailable audit and previous completion claims.

## Text-rendering correction — 2026-12-02

The latest native implementation capture is [wpf-text-corrected.png](./wpf-text-corrected.png). The captures and metrics labelled “final” below describe the preceding visual-matching pass, not this subsequent text correction.

The thin/uneven text report was investigated in the WPF host. It forced grayscale rasterization, disabled layout rounding, and translated small labels by one DIP after layout. The correction enables ClearType and device-pixel-aligned layout, removes the manual small-label/timer baseline translations, and retains Ideal proportional text formatting. Manrope assets, original font sizes, weights, colors and explicit line heights are unchanged; no blanket bolding or replacement font was introduced. These settings address native rasterization/alignment, not missing font weights. They do not prove that every subjective readability issue is resolved on every display.

A first test with Display text formatting was rejected because it noticeably changed character advances. Its [capture](./wpf-text-after.png) and [metrics](./text-rendering-metrics.json) remain available as iteration evidence. The retained Ideal/ClearType configuration better preserves the reference's proportional spacing.

| Latest evidence | File |
|---|---|
| Independent original, unchanged | [Lovable reference](./reference-1360x820.png) |
| Previous implementation, same viewport/state | [Before](./wpf-final.png) |
| Actual Windows client capture, corrected text | [After](./wpf-text-corrected.png) |
| Reference left / corrected WPF right | [Side by side](./text-corrected-side-by-side.png) |
| Strict pixel difference, 4x visualization | [Difference](./text-corrected-difference.png) |
| Original / before / after text crops | [Text details](./text-detail-comparison.png) |
| Unmasked raw metrics | [Metrics](./text-corrected-metrics.json) |

Matched client content: **1360 × 820, 96 DPI / 100% scaling**. Latest strict difference: **144,422 / 1,115,200 pixels = 12.9503%**, mean absolute channel error **4.1639 / 255**. Previous pass: 12.3041%, 2.8513 / 255. Pixel-aligned layout and different glyph rasterization increase this whole-page residual; this is not reported as improved pixel parity. No tolerance or masking was added. Text details include native-size crops and explicitly labelled 2× nearest-neighbor enlargements; the measured full screenshots are not resized.

Verification after correction: Desktop build succeeds with **0 warnings / 0 errors**; **9/9 native Windows UI Automation checks pass** again ([results](./functional-results.json)); editor diagnostics show no errors. The screenshot was inspected for visible text clipping. Changes are confined to [MainWindow.xaml](../../src/AVSystem.Desktop/MainWindow.xaml), removal of text-only transforms in [LovableShell.cs](../../src/AVSystem.Desktop/LovableShell.cs), and testing evidence. No backend or unrelated page changes. Higher display scaling and alternate monitor subpixel arrangements remain unverified; ClearType appearance depends on Windows/display configuration. An older Debug instance was left running untouched; the verified launched executable is the Visual build.

![Text-rendering detail comparison](./text-detail-comparison.png)

## Authoritative source and implementation

Only [Forntend-lovable](../../../Forntend-lovable/) was used as the visual reference. Its [shell](../../../Forntend-lovable/src/components/operations/shell.tsx), [Overview](../../../Forntend-lovable/src/components/operations/overview.tsx), [shared components](../../../Forntend-lovable/src/components/operations/common.tsx), [buttons](../../../Forntend-lovable/src/components/ui/button.tsx), [dialogs](../../../Forntend-lovable/src/components/ui/dialog.tsx), [stylesheet](../../../Forntend-lovable/src/styles.css), [font declaration](../../../Forntend-lovable/src/routes/__root.tsx), provider/prototype state, branding images and Lucide SVG primitives were inspected. The existing newer `dist/client` + `dist/server` build was served without modifying the reference project. Neither frontend-codex nor any WPF screenshot was used as the original baseline.

The application remains native WPF: grids, borders, text, vector paths, buttons, scroll viewers and client-area modal overlays. It does not embed the reference website or display reference screenshots as its UI. Existing ShellViewModel navigation commands and event text are reused. Core, Infrastructure, database schemas, migrations, API contracts and persistence code were not edited.

## Evidence

| Artifact | File |
|---|---|
| Independent original reference | [reference-1360x820.png](./reference-1360x820.png) |
| Final native WPF client capture | [wpf-final.png](./wpf-final.png) |
| Side by side: reference left, WPF right | [final-side-by-side.png](./final-side-by-side.png) |
| Pixel difference | [final-difference.png](./final-difference.png) |
| Raw metric results | [final-metrics.json](./final-metrics.json) |
| Reference viewport and element bounds | [reference-1360x820.json](./reference-1360x820.json) |
| Native client rectangle and DPI | [wpf-final.json](./wpf-final.json) |
| Source measurements and color conversion | [source-measurements.json](./source-measurements.json) |

![Independent Lovable reference](./reference-1360x820.png)

![Native WPF implementation](./wpf-final.png)

![Side-by-side comparison](./final-side-by-side.png)

![Pixel difference, 4x intensity for visibility](./final-difference.png)

The historical implementation-final.png is implementation-only evidence from an earlier attempt, never the reference. The exploratory reference-candidate-lovable.png had a viewport mismatch and is excluded from final measurements.

## Matched conditions and method

- Reference: dedicated headless Chrome controlled through CDP; CSS viewport 1360 x 820, DPR 1, zoom 1, light theme, expanded sidebar, Overview, top scroll position.
- WPF: actual running AVSystem.Desktop executable; per-monitor-DPI-aware Windows client rectangle capture, 1360 x 820 physical pixels, 96 DPI / 100% scaling. Window title bar and OS borders are excluded, not resized or stretched after capture.
- Manrope webfonts and all reference images were awaited. WPF embeds static instances of the original Manrope variable font at 400, 500, 550, 600, 650, 700, 750 and 800. The original logo PNG hashes match the copied resources. Both scenes use the prototype's initial 12:34 timer state; the browser test clock suppresses intervals to make it deterministic without changing visible layout.
- The integrated browser's viewport reporting and screenshot canvas were inconsistent, so those captures were replaced by dedicated Chrome captures. Saved JSON records actual viewport, DPR, zoom, font, sidebar bounds, browser errors and overflow.
- Strict changed-pixel percentage: `100 * count(any R/G/B channel differs) / (width * height)`. Threshold is **zero**. No masks, ignored regions, alignment warps or comparison tolerances. Mean absolute channel error uses raw RGB channel differences on the 0-255 scale.
- Difference images show raw absolute RGB differences amplified 4x for inspection. Amplification changes only visualization, not the computed metric.

## Iterative corrections and results

All saved iteration images use the independent Lovable baseline.

| Reference viewport pass | Strict changed pixels | Mean channel error / 255 | Main correction |
|---|---:|---:|---|
| 01 | 13.8462% | 5.6769 | Initial native translation |
| 02 | 13.4022% | 5.0412 | Navigation/profile alignment, tracking, arrows, progress |
| 03 | 13.0690% | 4.4374 | Tabular digits, button text/shadow separation |
| 04 | 13.2159% | 4.3381 | Panel shadows, lower panel structure, footer; more low-intensity shadow pixels differ |
| 05 | 12.7197% | 3.8885 | Native scrollbar templates |
| 06 | 12.4333% | 2.9639 | Measured baseline compensation, responsive wrapping and CSS cascade corrections |
| Final | 12.3041% | 2.8513 | Measured navbar control dimensions and overflowing avatar |

Final main capture: **137,215 / 1,115,200 pixels differ (12.3041%)**. The mean channel error is **2.8513 / 255**. These are not a pixel-perfect result or an acceptance threshold.

Additional independent comparisons:

| State / viewport | Strict difference | Evidence and raw metric |
|---|---:|---|
| Lower page, 1360 x 820 | 12.1897% | [comparison](./bottom-final-side-by-side.png), [diff](./bottom-final-difference.png), [metrics](./bottom-final-metrics.json) |
| Collapsed, 1360 x 820 | 10.6270% | [comparison](./collapsed-final-side-by-side.png), [diff](./collapsed-final-difference.png), [metrics](./collapsed-final-metrics.json) |
| Primary-button hover, 1360 x 820 | 12.6315% | [comparison](./hover-side-by-side.png), [diff](./hover-difference.png), [metrics](./hover-metrics.json) |
| Responsive 1200 x 820 | 13.2079% | [comparison](./responsive-1200-side-by-side.png), [diff](./responsive-1200-difference.png), [metrics](./responsive-1200-metrics.json) |
| Responsive 960 x 820 | 11.9868% | [comparison](./responsive-960-side-by-side.png), [diff](./responsive-960-difference.png), [metrics](./responsive-960-metrics.json) |
| Responsive 480 x 820 | 14.8692% | [comparison](./responsive-480-side-by-side.png), [diff](./responsive-480-difference.png), [metrics](./responsive-480-metrics.json) |

The lower-page difference fell from 25.5447% to approximately 12.19%; final collapsed difference is approximately 10.63%. Consult each raw metric file for exact results. Responsive results still show greater residual differences at 480px and are not asserted to match perfectly.

## Reproduced design values and details

- Expanded sidebar 226 DIP, narrow desktop override 205 DIP at <=1250px, collapsed/<=1000px sidebar 72 DIP; navbar 66 DIP.
- Manrope weight instances, original four-tile full logo/tagline and icon-only mark, original Lucide SVG shapes and 2/24 stroke ratio.
- OKLCH colors converted to 8-bit sRGB through Chrome canvas; primary #005B66, sidebar #131626, page #F5F7F9, foreground #1B212F, border #DCE1E6. The complete extracted palette is in source-measurements.json.
- Exact source spacing/grid ratios, compact-height override, white brand region, setup box, active teal inset, badge treatments, profile footer, navbar controls, event strip, four summary cards, live panel, Up next, timer, device/OBS/output cards, alerts/activity and footer.
- Separate background-only shadows preserve text rendering. A measured DirectWrite baseline compensation is applied without changing CSS-derived line boxes. Timer uses OpenType tabular numerals.
- Height/width-responsive wrapping, sidebar scrolling, client-area scrolling, mobile metadata/action wrapping and button hover backgrounds are native WPF implementations.

## Functional verification

- Solution build: passed with zero warnings and errors. Separate Visual/Verification build outputs avoid overwriting an already-running older Debug instance.
- Existing xUnit/VSTest regression suite: **3 passed, 0 failed**; [TRX](./test-results/regression.trx).
- Native Windows UI Automation: **9 passed, 0 failed**; [results](./functional-results.json). Tests cover Overview startup, Events/Overview navigation, collapse/expand, Readiness shortcut, network-status presentation toggling/restoration, timer adjustments/restoration, and Help/Notifications/Profile opening and closing.
- Dialog checks wait for the expected title and Close button rather than assuming a fixed animation/JIT delay. Original fixed-delay/owned-window checks failed; the UI was translated to the reference's client-area overlay structure and checks were rerun successfully.
- Editor diagnostics reported no errors in the edited WPF files.
- Reference browser captures report no JavaScript exceptions or failed network loads; images/fonts loaded and no document-level horizontal overflow at tested widths. Native captures were inspected for clipping, and responsive layout defects found in earlier passes were corrected. No native horizontal scrollbar is introduced.

These checks do not claim that the unimplemented company API, real device connectivity, synchronization, presentation playback or real timer service have been implemented or end-to-end tested. The original repository exposes a shell with prototype event/status data and placeholder destinations. This task preserves that boundary; network/timer controls in these tests exercise presentation state only. The navbar event entry still navigates to the existing Events destination rather than inventing a production event service.

## Files changed in this implementation turn

- [MainWindow.xaml](../../src/AVSystem.Desktop/MainWindow.xaml): host the scoped native Lovable shell; content sizing/text rendering settings.
- [LovableShell.cs](../../src/AVSystem.Desktop/LovableShell.cs): native Overview, sidebar, navbar, vector icons, responsive rules, modal controls and styles.
- [AVSystem.Desktop.csproj](../../src/AVSystem.Desktop/AVSystem.Desktop.csproj): embed reference assets/fonts/icons.
- [Assets](../../src/AVSystem.Desktop/Assets/): LovableLogo.png, LovableSymbol.png, LovableIcons.json, Manrope variable source/static instances and original font/icon licenses.
- This testing directory: reference host/capture, DPI-aware Windows capture/diff, font instancing and UI Automation scripts; screenshots, measurements, report and test results. Tool packages/browser profile are gitignored.

ShellViewModel.cs and the older Technite logo working-tree changes predated this implementation turn and were preserved. No unrelated page files or backend files were modified.

## Remaining differences / limitations

1. The strict pixel difference is nonzero. DirectWrite versus Chrome/Skia glyph rasterization/hinting, SVG stroke antialiasing, PNG resampling, rounded corners and shadow kernels still differ. The diff images also expose small remaining baseline/edge and spacing differences; the entire residual is not dismissed as antialiasing.
2. Native modal contents and native menu/navigation interactions are functional but have not received the same comprehensive pixel matching as the main expanded/lower/collapsed screenshots. Exact reproduction of every dropdown, focus and overlay state remains unverified.
3. The 480px responsive comparison has the largest residual error. Some small-screen proportions and line wrapping still differ, although the prominent title/metadata clipping was corrected.
4. Only 96 DPI / 100% display scaling was screenshot-compared. Per-monitor-DPI-aware capture is implemented, but 125%, 150%, multiple monitors and alternate Windows text settings were not separately verified.
5. Event/status fixtures remain prototype data. This work does not introduce or imply production backend integration, and does not modify the existing domain or persistence architecture.

Accordingly: substantial scoped implementation and actual iterative visual verification are delivered, but full pixel-perfect conformance is **not claimed**.

## Reproduction

1. `node testing/overview-visual/reference-host.mjs` serves the existing Lovable build on 127.0.0.1:4319.
2. Start a dedicated Chrome session with remote debugging port 9322 and device scale factor 1; `node testing/overview-visual/reference-capture.mjs 1360 820 reference-1360x820` records the independent reference and metadata. Optional states: expanded, collapsed, bottom, hover.
3. Build/run the actual WPF project. `visual-check.py capture <HWND> <output.png> 1360 820` restores/resizes its window using DPI-aware Windows APIs and captures only its client area. Dependencies are Pillow and fontTools; prepare-fonts.py regenerates static font instances.
4. `visual-check.py compare <reference.png> <wpf.png> <prefix>` generates raw metrics, side-by-side and amplified diff.
5. `powershell.exe -NoProfile -File testing/overview-visual/uia-functional.ps1` repeats the native control checks against the Visual build.
