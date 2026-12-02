# Test report

Environment: Linux x64, .NET SDK 10.0.404. Parser smoke executable: 12 cases passed (IPv6, IDN, invalid ports, credential rejection and URI syntax). It does not test networking, Windows, WPF or performance. Windows runtime smoke and all acceptance integration/performance tests: NOT RUN.

Commands: `dotnet run --project tests/ProxyHunter.Smoke -c Release`; `dotnet build ProxyHunter.sln -c Release`. Build and packaging outcomes should be updated after execution.

Actual results: Release solution build PASS, 0 warnings and 0 errors; parser smoke PASS, 12/12 cases; framework-dependent win-x64 publish PASS on Linux. Cross-compilation does not demonstrate that the EXE runs on Windows. No self-contained build or installer. Generated EXE and ZIP are unsigned.

## Catalog update — Linux x64

.NET SDK 10.0.404: locked restore PASS; Release build PASS (0 warnings, 0 errors); smoke PASS (12 parser cases plus catalog initialization repeated twice, deduplication, keyset pagination, reopen persistence, transaction rollback, cancellation, and insertion/pagination of 100,000 synthetic records). This is a functional catalog check, not a Windows performance or UI benchmark. Windows tests, network protocol tests and full acceptance remain NOT RUN. Previous 0.1.0 ZIP predates catalog changes and is not a build of the current code.

## Local source registry — Linux x64

Locked restore and Release build PASS (0 warnings/errors). Smoke PASS: local source create/read/update/delete, migration of a v1 catalog retaining its endpoint, and pre-migration SQLite backup with v1 schema. Existing parser and 100,000-row catalog checks also passed. No Windows WPF runtime or remote/network source tests were performed.

## One-shot HTTPS TXT import — Linux x64

Release build PASS, 0 warnings/errors. Smoke tests PASS: 15 IPv4/IPv6 address-policy cases, four rejected URL shapes, fixture HTTP responses for TXT parsing/deduplication, redirect, oversize and invalid body. Fixture responses use an injected handler and do not verify actual DNS, TCP or TLS. Live HTTPS, DNS rebinding, redirects across real connections, cancellation during body transfer, Windows WPF and performance are NOT RUN.

## Controlled TLS fixture — Linux x64

Release build PASS with zero warnings/errors. Local loopback TCP/TLS: successful TXT download, wrong hostname rejection, untrusted certificate rejection and body-read cancellation PASS. Mixed public/private address list rejected before socket creation. Tests explicitly inject loopback and a test-only trust root; production policy and trust remain unchanged. No real external DNS or public HTTPS endpoint was tested. Windows tests NOT RUN.

## Persistent remote sources — Linux x64

Locked restore and Release build PASS, 0 warnings/errors. Smoke PASS for remote source insert/read/update/delete, duplicate rejection, refusal of URLs with queries, migration from v2 and creation of a backup. Existing catalog and controlled TLS checks also pass. Windows UI and real external DNS NOT RUN.

## Source result tracking — Linux x64

Release build PASS, 0 warnings/errors. Smoke PASS: success/failure result persistence, retention of last success after failure, count and error validation, stale result clearing on source modification, migration from v3 and backup. Existing catalog and local TLS smoke tests pass. Windows UI, interruption between import and statistics write, and scanner integration NOT RUN.

## Preview packaging pass

Linux Release build: PASS, 0 warnings/errors. Existing smoke checks plus profile lease exclusion/release: PASS. win-x64 FDD and SCD cross-publish: PASS. Windows CI and package results must be read from the linked workflow. No physical Windows UI or resource measurements have been performed.

Initial protocol engine: Linux Release build/smoke PASS; real loopback HTTP forward and SOCKS4/4a/5 handshakes, expected HTTP body, wrong-body 200 rejection, no-healthy-target Inconclusive, 1,000 candidate bounded pipeline and sink-failure cancellation. Fixtures implement controlled proxy protocol responses; they do not prove interoperability with arbitrary public services. CONNECT/TLS-to-proxy/auth/HTTPS-through-proxy, Windows UI and scanner persistence NOT RUN. Host limit and endpoint deadline changes require final rerun/CI.

Final locked restore, Release build (0 warnings/errors), and complete smoke executable including host limit/deadline changes: PASS on Linux. Windows CI is triggered on push; result must be checked separately.
