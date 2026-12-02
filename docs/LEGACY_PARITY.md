# Functional parity

| Legacy function | Current implementation | Evidence |
|---|---|---|
| Text endpoint import | TXT/URI normalization and deduplication | Parser/catalog smoke |
| Catalog | SQLite persistence and keyset paging, incomplete metadata | 100,000-row smoke |
| Sources | Manual local/HTTPS TXT lists | Source CRUD and TLS fixtures |
| Scanner, classification | Missing | FAIL |
| Proxy switching, gateway, rotation | Missing | FAIL |
| Windows proxy, tray | Missing | FAIL |
| Binary WNR import | Unsupported, no confirmed format fixtures | NOT RUN |

No proprietary code, scripts, licenses or assets are included. This table describes functional scope, not reverse-engineered equivalence.
