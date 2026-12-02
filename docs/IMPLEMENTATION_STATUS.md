# Implementation status — 2026-12-02

Repository was empty (GitHub confirmed), with no base SHA. This is 0.1.0 development work, not a 1.0 release. A local TXT import UI, endpoint parser and SQLite catalog exist. Imported items are persisted but never verified. No network or Windows system settings are changed.

| Acceptance | Status | Current situation / next step |
|---|---|---|
| A01 | BLOCKED | Partial source builds in Release on Linux; no CI or full application. |
| A02 | FAIL | TXT import and basic SQLite persistence exist; no source manager or scanner. |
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
