# Actual WPF visual inspection — 2026-12-13

Open [the capture gallery](index.html). There are 47 PNGs: six states plus the dim flashing phase for two renderer roles at three output sizes, and five actual operator-view states.

This harness uses the existing `TimerOutputWindow` and `TimersView` classes without changing production source. All time values are isolated inspection fixtures; no operational authority, physical routes, receiver commands or network endpoints are created. The existing Media Server and receiver processes remain separate. The safe presenter window hosts the existing renderer's content with only ordinary Windows chrome outside it. Separate inspection controls select state, role and preview size.

Output windows used for capture are off-desktop, not assigned to the primary monitor. Captures use WPF VisualBrush/RenderTargetBitmap at exact requested PNG dimensions, preserving the actual WPF background and rendered content while avoiding inherited DPI capture clipping. They are visual-tree captures of instantiated WPF windows, not screen photographs, reference artwork or independent hardware-delivery evidence. Initial clipped captures were overwritten after correcting the capture harness; production renderer was unchanged.

Live preview sizes are approximately half-size to remain safely windowed. Full-resolution captures are 1920×1080, 1280×720 and 1366×768. The operator fixture is a separate scrollable window, not the complete production shell. Source and receiver application windows remain running separately.

Observed design: dark #181E2A output background, bold white countdown, LightGreen/Orange/Salmon cue labels, Goldenrod stale line. Presenter digits dim to 35% every other half-second at 00:45. Audience/timer-only role omits cue text, stale text and flashing. Output has no progress bar or paused-state label; the operator view has both. Digit size is Viewbox-scaled, not fixed physical size, and changes when longer labels constrain the layout. Stale receiver display here is an injected stale projection, not a new network-failure test.

Inspected representative normal, warning, critical/dim, expired, stale and timer-only captures across all three resolutions; text fits in those captures. Long-distance readability, projector contrast, physical pixel mapping/DPI and presentation/capture isolation require hardware review. No visual approval is implied.

Build/run (inspection tooling only):

```powershell
dotnet build testing/timer-output-preview/Preview.csproj --no-restore --configuration Debug -p:OutputPath=bin/PreviewFinal/
./testing/timer-output-preview/bin/PreviewFinal/Preview.exe ./testing/timer-output-preview/captures
```

No production source, styling, timer synchronization or audio settings were changed for this inspection. No staging/commit/push or physical LAN testing was performed.
