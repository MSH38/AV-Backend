# Device Health Monitoring D2

Authorized 2026-12-16 under DEC-003. D1 was finalized separately as local commit `6d88583` after full regression: 230 .NET passed, four existing skips; five JavaScript passed. Cross-PC D1 acceptance remains pending. D2 is uncommitted and does not authorize remote viewing, keyboard/mouse control, presentation/file transfer, OBS control or timer authority changes.

## Actual device observations

The Devices table and selected-device details now display authenticated remote hostname, configured name, connection IP/role, last seen, measured HTTP round trip, system CPU and physical RAM usage, available local fixed-volume disk space, connected displays/resolutions, application assembly version, PowerPoint process presence, and telemetry freshness.

The existing pinned mutual-TLS heartbeat carries an optional health object only after trust is checked. Discovery, identity inspection and pairing do not expose telemetry. D1-only peers remain compatible: presence can be connected while telemetry is explicitly unavailable. Health never becomes a trust or display-routing grant, and is never persisted in the trusted-device registry or supplied to public OBS Browser Sources.

One background Windows sampler per running management service collects CPU/RAM/process state about every two seconds, with disk/display inventory cached for ten seconds. CPU uses GetSystemTimes deltas; physical memory uses GlobalMemoryStatusEx; ready fixed volumes use DriveInfo; displays reuse existing PhysicalDisplays enumeration; PowerPoint uses read-only process-name enumeration. No process titles, presentation filenames, file contents, COM automation or input control are collected. CPU starts unavailable until a real delta exists; failures remain unknown, never a fabricated zero/healthy status. The static Events test-data gate does not simulate or alter telemetry.

Independent, sequential per-peer pollers reuse HTTP connections and allow multiple Podiums without one offline peer blocking others. Each request has a timeout and only one request per peer is in flight. Round trip includes HTTP/TLS/serialization overhead and is not one-way network latency. A local monotonic cache requires both recent authenticated receipt and sample sequence progression within eight seconds; remote wall-clock skew cannot turn frozen data fresh. New sampler sessions allow sequence reset after restart. Failed, frozen, stopped or revoked telemetry is marked unavailable/stale and live metrics are hidden. Historical hostname/version and timestamps are labeled as last-reported. PowerPoint process presence is not presentation/live status, and monitor inventory is not routing/capture isolation proof.

## Verification

- 20 focused .NET tests passed, zero failures/skips: D2 freshness/validation, authenticated heartbeat access, multiple Podiums, isolated offline/reconnect/revocation behavior, plus D1 and existing timer transport regression coverage.
- Desktop build: zero warnings/errors.
- Native WPF: existing D1 trust survived the upgrade; actual OS hostname, version, CPU/RAM, fixed-disk inventory, display resolutions and PowerPoint status rendered on the Media Server. The reported hostname and PowerPoint state matched this PC's actual environment/process state. Stopping the Podium produced disconnected/stale indicators and hid live metrics; restart recovered fresh telemetry without pairing again.
- Both native processes run on one PC, so they truthfully report the same physical host resources. No separate Podium PC was available. Cross-PC timing, firewall/VLAN behavior and target-hardware inventory/presentation coexistence remain pending; D1's prior Wi-Fi scan found no compatible external peer. No completed OBS acceptance or soak test was repeated.

The verified Media Server is left on Devices, with its Podium window running for inspection. Management listeners are loopback-bound for these local tests; the existing OBS loopback content service was restored without starting a timer or changing OBS production. No D2 commit or push has been made.

## D2 finalization

Full regression before D3: **233 .NET passed, four pre-existing skips, zero failures; five JavaScript passed, zero failures**. D2 finalization was explicitly authorized. The reviewed commit contains only source, tests and portable documentation; it excludes credentials, runtime trust/identity files, diagnostics, captures and generated artifacts. Cross-PC acceptance remains pending. No push is authorized.
