# Performance report

NOT RUN: all Windows memory, CPU, startup, catalog latency and artifact size budgets. This prototype has no SQLite catalog and uses a bounded in-memory import. Measurements from the requested Windows machines are required before any budget can be marked PASS.

0.2.0 preview cross-published ZIPs (Linux-generated archives): FDD 1,335,618 bytes, SCD 64,385,275 bytes. These sizes are below the ZIP goals, but apply only to incomplete functionality. Windows memory/CPU/startup/UI latency remain NOT RUN. `scripts/measure-process.ps1 -ProcessId <id>` samples Private Bytes, Working Set, handles and 60-second CPU without forcing GC or changing the working set. CI-generated ZIPs may differ in compression/size.
