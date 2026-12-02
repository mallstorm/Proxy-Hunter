# Implementation status — 2026-12-02

Repository was empty (GitHub confirmed), with no base SHA. This is 0.1.0 development work, not a 1.0 release. A local TXT import UI, endpoint parser and SQLite catalog exist. Imported items are persisted but never verified. No network or Windows system settings are changed.

| Acceptance | Status | Current situation / next step |
|---|---|---|
| A01 | BLOCKED | Partial source builds in Release on Linux; no CI or full application. |
| A02 | FAIL | TXT import and SQLite persistence exist; a local TXT source list can be saved and manually refreshed. One-shot HTTPS TXT import exists; no persistent network source manager or scanner. |
| A03 | FAIL | URI syntax only; implement protocol handshakes and controlled integration fixtures. |
| A04–A05 | FAIL | No validation or target manager. |
| A06–A07 | FAIL | No history, rating, geolocation or source registry. |
| A08–A10 | FAIL | No gateway, connection manager or Windows integration. |
| A11–A13 | NOT RUN | 100,000-row catalog pagination passed on Linux; no Windows UI, performance or stress measurements. |
| A14 | FAIL | Basic WPF import only; no tray, languages, or full UI. |
| A15 | FAIL | TXT only; CSV, JSON, exports and legacy import absent. |
| A16 | FAIL | Credentials rejected, but full security requirements are unimplemented and unreviewed. |
| A17 | BLOCKED | Framework-dependent prototype cross-compiled on Linux; runtime not tested on Windows; no self-contained package, installer, signature or release. |
| A18 | FAIL | Required documentation incomplete. |

Tests and measurements are recorded in TEST_REPORT.md. Windows 10/11 runtime, UI, resources, physical-machine smoke tests and signing remain unverified. The app does not implement scanner or proxy switching; do not treat the build as production ready. Next: build the storage, policy, scanner and integration test fixtures before adding connection and Windows integration. WNR import remains unsupported until its format can be established with safe fixtures.

## Continuity update

The project-wide instructions were installed as `AGENTS.md` and the previously supplied specification was copied unchanged to `docs/SPECIFICATION.md`. Branch: `feature/proxy-hunter-v1`; baseline for this update: `eb25285e180d6e8c27b02ccb6326be56f14808ed`. This documentation-only update does not change or newly validate the prototype. Next concrete step: implement and test the SQLite-backed catalog and migration layer, then integrate bounded scanner queues and controlled protocol fixtures as described in the specification. Windows runtime, full application, CI, setup and release remain outstanding.

## Catalog update

Branch: `feature/proxy-hunter-v1`; base SHA: `e2179aa20bc08cf2147e9257fdcecd49b1259328`. Added SQLite v1 schema, transactional insertion and deduplication, WAL, keyset pagination and UI integration with 200-row pages. Import remains bounded to 4 MiB and 20,000 unique entries per file. SQLite initialization and import run off the UI thread. Dependencies are pinned with NuGet lock files; SQLitePCLRaw native library is pinned to 3.53.3 to address the vulnerability reported for 2.1.11.

Linux: `dotnet restore ProxyHunter.sln --locked-mode`, `dotnet build ProxyHunter.sln -c Release --no-restore`, and `dotnet run --project tests/ProxyHunter.Smoke -c Release --no-build` passed; 12 parser cases plus catalog tests including 100,000-row pagination. No Windows UI/runtime tests or Windows resource measurements were performed. This is not yet the complete catalog required by the specification: single-profile ownership, migration backups, metadata, history, search, filtering and higher-volume streamed ingestion remain. No scanner, network validation, gateway or system proxy integration exists. Next: add catalog schema/ownership and source manager, followed by controlled protocol fixtures and the bounded scanner.

## Local source registry update

Branch `feature/proxy-hunter-v1`, base `7cc61701b288ead57c1fc1284402b450c77bd5f6`, version 0.1.0. Added local TXT source persistence and manual refresh/removal in WPF; removal does not delete source files or imported endpoints. Schema v2 adds the local_sources table; an existing v1 database is backed up using the SQLite backup API before transactional migration. Maximum 1,000 saved sources; no automatic refresh or network requests. The storage API supports editing and enabled state but UI does not yet expose those controls. Remote registries, network source policy, statistics, quarantine, backoff and endpoint-source associations remain unimplemented. Backups accumulate and currently require manual management.

Linux x64 / .NET SDK 10.0.404: locked restore, Release build (0 warnings/errors), and smoke tests PASS, including v1 migration, backup version, source create/update/delete, parser and 100,000-row catalog test. Windows execution and performance NOT RUN. Next: implement safe remote source loading with redirect and DNS protections, source bookkeeping and bounded ingestion, followed by controlled protocol fixtures and scanner. No runnable release is claimed.

## One-shot HTTPS TXT import

Version 0.1.0; branch `feature/proxy-hunter-v1`; base SHA `7ea95a92c0f9b510c91bda54993a8be5e7b83814`. Added one-shot HTTPS TXT import in the WPF window. Only port 443, no URI credentials, fragments, redirects, system proxy, or automatic refresh. DNS is resolved once per connection, non-public IPv4 answers cause refusal, checked public IPv4 is used for the socket, and standard TLS validation applies to the hostname. IPv6-only sources are not supported. Response cap is 4 MiB and 20,000 unique endpoints, total deadline 30 seconds, empty or invalid lists fail. Imported endpoints remain unverified. URL is not saved as a registry entry.

Linux .NET 10.0.404: Release build and smoke tests pass, including address policy, URL restrictions and mocked HTTP response handling (redirect, empty list, size and parsing). Real HTTPS/DNS connection, TLS failure, DNS rebinding, cancellation during body transfer, and Windows UI are NOT RUN; fixture handlers do not exercise socket/TLS policy. Automatic source refresh, persistent remote registry, ETag, source health/quarantine, streaming database batches, scanner and protocol validation remain unimplemented. Next: add controlled TLS/DNS integration tests, persistent remote source state and bounded ingestion before scanner work.

## Controlled HTTPS integration tests

Branch `feature/proxy-hunter-v1`; base `bb20d5e66996c0757696f870a7f5da096b1105d4`; version 0.1.0. Added real local TCP/TLS fixture tests for a successful HTTPS TXT transfer, rejection of wrong hostnames and untrusted certificates, and cancellation while reading the response body. A mixed public/private DNS answer is rejected before connection. Production still uses the public IPv4 policy and normal system trust; the test explicitly injects loopback routing and a temporary custom trust root, only within the test process.

Release build and smoke tests passed on Linux .NET SDK 10.0.404 (0 build warnings/errors). These tests do not exercise actual external DNS resolution, live redirect chains, IPv6 sources, or WPF on Windows. Persistent remote source registry, source health and backoff, scanner and connection features are still missing. Next: implement persistent remote source management and its bounded import pipeline, then protocol fixtures and scanner. Windows measurements and release remain NOT RUN.

## Persistent HTTPS source list

Branch `feature/proxy-hunter-v1`; base SHA `4799a9d14135899736d986e473330e1ab6b78aba`; version 0.1.0. Added schema v3 and a persisted HTTPS source list with protocol hint, manual selection/import and removal in WPF. Migration from an existing catalog creates a pre-v3 SQLite backup; imported endpoints and source files remain on source removal. Stored URLs must be HTTPS on port 443 with no userinfo, query or fragment; never put secrets in URL paths. One-shot imports may still use query strings and are not automatically saved. There is no background refresh.

Linux / .NET 10.0.404: locked restore, Release build with zero warnings/errors and smoke tests PASS. Checks cover source persistence, edit/delete API, duplicate and query rejection, v2 migration and backup, plus prior catalog and controlled TLS tests. WPF execution on Windows NOT RUN. Edit/enable UI, source statistics, conditional requests, health/quarantine, remote registry signature, DNS integration and endpoint-source associations are not implemented. Scanner, gateway, system proxy and release remain absent. Next: build source-result bookkeeping and controlled HTTP proxy protocol tests before implementing a bounded scanner.

## Source result tracking

Version 0.1.0; branch `feature/proxy-hunter-v1`; base `278194be242f93a66348f1f3f782419d9ce2391b`. Schema v4 saves the last completed attempt, last successful attempt, valid/inserted counts from the last success, and a bounded error category for saved HTTPS sources. A failed attempt preserves previous successful counts; changing URL/protocol clears stale history. The selected source displays this information. Existing databases receive a pre-v4 SQLite backup. Manual import only; counts describe syntactically valid endpoints, not verified proxies. Import and statistics are separate database operations, so interruption between them can leave statistics stale.

Linux .NET 10.0.404 Release build 0 warnings/errors; smoke PASS for successful/failed attempts, validation, stale-history clearing, v3 migration/backup, existing source/catalog and controlled TLS cases. Windows runtime NOT RUN. Scheduler, source backoff/quarantine, ETag, provenance links, persistent queue, actual proxy verification and gateway remain unimplemented. Next: make source import/result recording transactional and implement bounded scanner using controlled HTTP proxy fixtures.

## Packaging and profile lifecycle pass

Base SHA `19a9bffd4d40a1a451032454b093d58bed97ef84`; version 0.2.0 preview, still incomplete. Added lifetime profile ownership, portable.marker/data selection, centralized version, pinned Windows Actions, FDD/SCD packaging and per-user Inno Setup source. Installer preserves catalog data on uninstall and makes no system proxy changes. CI/package execution results must be assessed separately from source availability. Full scanner, protocol verification, target manager, source automation, provenance, gateway, rotation, Windows proxy restore, tray, localization and resource acceptance remain FAIL/NOT RUN. This preview cannot provide proxy connectivity and must not be presented as release 1.0. Physical Windows 10/11 testing, memory/CPU budgets and signing remain unavailable. No signing certificate was used.

Windows CI run https://github.com/mallstorm/Proxy-Hunter/actions/runs/46965048038 passed build, smoke tests and FDD/SCD/setup packaging. Initial runs exposed a Windows TLS fixture key-loading issue and RID-specific lock mismatch; both were corrected without disabling tests. CI artifacts are available on the run. This environment cannot download the artifact storage redirect (Forbidden), so local post-download verification was blocked. A separate trusted-branch release job publishes these artifacts as an explicitly incomplete prerelease after successful Windows packaging. Windows physical-machine/UI/install/resource checks remain NOT RUN. The request to complete every remaining feature is NOT fulfilled by this preview; the missing engine and connection functions listed above remain FAIL.

## Published preview evidence

Windows CI and release succeeded: https://github.com/mallstorm/Proxy-Hunter/actions/runs/46965560584 . Source release commit `1f7fef0e7aa2a282540c744d80bf6534fdc266b0`. Prerelease https://github.com/mallstorm/Proxy-Hunter/releases/tag/v0.2.0-preview-46965560584 contains FDD ZIP (1,373,192 bytes), SCD ZIP (66,473,115 bytes), per-user setup EXE (47,401,102 bytes), SHA256SUMS.txt and BUILD-REPORT.md. All unsigned. Windows runner passed build and smoke tests, including local TLS and profile locking; physical Windows, WPF interaction and install/uninstall NOT RUN. Source/build delivery is available, but full functional acceptance remains failed due to missing scanner/connection modules. The full remaining implementation request was not completed in this pass.

## Initial real protocol scanner engine

Base SHA `3ea107807176f6e78e1ee749a69aa9d05e8bac1e`; version remains development preview 0.2.0. Added Engine assembly, target body validation, direct baseline health check, actual proxied HTTP requests via .NET HTTP/SOCKS transports and strict default TLS. Public IPv4-only socket policy is enforced before each connection. UI can check a selected catalog endpoint using an explicitly entered Test Target and exact expected body. Open TCP or a fake 200 body is insufficient. Results Verified/Slow/Failed/Inconclusive, simple latency score, anonymity Unknown. Scores are provisional, no historical rating yet.

Bounded scan channel (256), 1–48 workers, cancellation, failure propagation and bounded 64-stripe per-host concurrency limit (2); endpoint deadline 20 seconds. API accepts up to 8 targets and checks their direct baseline before issuing work. Scanner queue is not persisted, pause/resume and crash recovery absent; no scan-all UI or stored check history yet. Baseline can become stale during a long scan. Target selection is explicit, not a shipped verified target registry. Protocol fixtures cover HTTP forward and unauthenticated SOCKS4/4a/5 handshakes and expected HTTP response, wrong-body 200 rejection, target outage and pipeline sink failure. CONNECT, TLS-to-proxy, credentials and HTTPS-through-proxy have not yet been verified by protocol fixtures and are not claimed complete. IPv6 proxy connections remain unsupported.

Gateway, rotation/failover, Windows system proxy restoration, tray and complete UI remain unimplemented. Published 0.2.0 release predates these scanner changes. No new scanner release is claimed until Windows tests and acceptance are checked.
