# D4 — secure remote mouse and keyboard control

D4 uses a separate, default-denied control permission and `/screen/control` TLS WebSocket. Control is session-only, requires fresh authorization after reconnect, releases held input on cancellation, revocation, focus loss, disconnect and termination, and never uses clipboard, file transfer, shell execution, UAC bypass or a new Windows session.

## Acceptance boundary

Local paired Media Server/Podium instances verified live screen frames, monitor-topology revocation and stale-frame clearing, explicit control status, emergency `Ctrl+Alt+Shift+F12` cancellation, and responsive application processes. The two instances share one Windows session, so mouse/keyboard landing in a separate physical operator session and PowerPoint coexistence require cross-PC hardware acceptance. DPI mapping uses physical monitor coordinates and virtual-desktop normalization; multi-monitor, scaling, fullscreen, protected-content and GPU-overlay behavior remain target-hardware checks.

The previously observed `ObsHybridTests.BurstIsReducedWithoutQueuedSnapshotsOrDuplicateRun` failure passed in isolation (1/1). Its test-only ephemeral-port handoff can race with another listener under parallel execution; this is environmental/test infrastructure contention, not a product regression. No production behavior or retry was changed. Final full .NET regression: 240 passed, 4 existing skips, 0 failures. JavaScript regression: 5 passed. Cross-PC and physical hardware acceptance remain outstanding.
