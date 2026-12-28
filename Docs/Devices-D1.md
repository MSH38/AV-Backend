# Device Management D1 — discovery and secure pairing

Authorized 2026-12-16 under DEC-003. Media Server authority and Podium presentation independence remain unchanged. D1 adds no remote screen/input, presentation transfer, OBS mutation or implicit timer/display permission.

## Setup and operation

Open **Devices** on the Media Server. Start the application with **--podium** on a Podium to open its device setup window without a timer authority. The existing **--timer-receiver** path is retained and links to device pairing. The built-in collapsible guide describes the same workflow.

Set a meaningful device name, choose an actual private/link-local IPv4 interface, and start management explicitly. Defaults are TLS **7445**, UDP discovery **7444**, and loopback-only binding until the operator selects a LAN IP. Ports/interfaces are session choices; reuse the same endpoint after restart. Configure firewall/network policy explicitly; D1 changes no firewall rules. Manual `https://IP:port` inspection works when broadcast discovery is blocked or the peer is on a routed private LAN.

Discovery is bounded, versioned, nonce-correlated and untrusted. Inspect the TLS identity, compare both full SHA-256 fingerprints on the actual devices through a trusted independent channel, confirm and request pairing. The other device must independently compare and approve locally. Requests expire after two minutes. No known identity is trusted by name, IP or announcement alone.

The implementation reuses TimerIdentity certificates from the current-user store and the existing pinned mutual-TLS approach. Public trust metadata and device names persist atomically per Windows user/role outside the repository; no private key or password is stored in the registry. Certificate replacement/expiry requires explicit re-pairing, not silent identity replacement. Multiple Podiums are supported; a Podium can trust only one active Media Server. Start management explicitly after application restart; trusted peers then reconnect without re-pairing. Connected means recent authenticated management heartbeat, not timer rendering/readiness or physical display verification. Last-seen UTC persists.

Unpair/revoke is persisted locally before attempting remote notification, and blocks management authentication here even if the remote device is offline. Offline peers may retain their record and must be explicitly re-paired. Existing timer senders/receivers also consult revocation before sending/accepting further state; timer event/hall selection and physical-role authorization remain separate. Legacy explicit timer certificate pairing is retained, never automatically enabled by discovery.

## Verification and limitations

Focused automated coverage includes real UDP discovery and mutual TLS, explicit approval/rejection, wrong certificate pins, two simultaneous Podiums, durable trust, restart/reconnect, revocation, malformed/manual address rejection, corrupt-registry fail-closed behavior and existing timer/OBS content regressions. Desktop build has zero warnings/errors.

Native WPF testing used separate Media Server and Podium processes on one PC: manual IP inspection, comparing actual local role fingerprints, two-sided approval, persisted heartbeat, disconnect/stale status, automatic reconnect without re-pairing, and unpair/revoke notification passed. A discovery scan on the real Wi-Fi interface returned zero compatible peers; listeners were returned to loopback. No second physical AV device was available. Cross-PC broadcast/firewall/VLAN behavior, power/network loss, actual presentation coexistence and timer-display isolation remain hardware acceptance work. Existing OBS production state was not changed and completed OBS acceptance was not repeated.

A full repository audit and full regression/soak runs were not performed; tests were focused on this increment. Registry files, pairing tickets, certificates, diagnostic output and build artifacts are not product source. No commit or push is authorized by this implementation step.

Final D1 verification: **33 focused .NET tests passed, zero failures/skips** (device management, existing timer transport, timer Browser Sources and public speaker content). Desktop build completed with zero warnings/errors. A targeted shutdown regression intentionally models a non-pumping desktop context. Native testing found and fixed a heartbeat-loop dispatcher capture during shutdown; maintenance now always starts on the thread pool. The corrected Podium process exited normally while paired, then restarted with the same identity and reconnected using persisted trust without another pairing approval. Authenticated device-name propagation was also verified.

The final Media Server Devices page and Podium device window were left running on loopback for inspection; the existing OBS loopback content service was restored without starting a timer or changing OBS production. The final local test pairing grants management presence only, not remote input or display permissions. Hardware acceptance remains as listed above. No changes have been committed or pushed.

## D1 finalization

The owner authorized D1 finalization before D2. Full regression: **230 .NET passed, four pre-existing transfer-workflow skips, zero failures; five JavaScript passed, zero failures**. Existing native evidence was reused; cross-PC/network/presentation/display acceptance remains pending. The source-only D1 commit excludes runtime registries, private certificates/keys, pairing tickets, credentials, diagnostics, captures and generated binaries. No push is authorized.
### Custom assignments are not pairing roles

The catalog assignment role `Other` can have a local Demo label and monitoring-display preferences. The existing D1 descriptor and trust registry still recognize only Media Server and Podium. Supporting additional authenticated peers would require an approved protocol/version compatibility plan, provisioning a distinct certificate-bound device identity, explicit trust and revocation behavior, and server-side event, hall, actor and per-operation authorization backed by a delegation policy. An unknown role must not inherit either existing peer role. No custom label or local configuration flag grants pairing, timer authority, transfer access, or remote control.
