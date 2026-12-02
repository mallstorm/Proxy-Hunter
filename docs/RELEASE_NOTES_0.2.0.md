Proxy Hunter 0.2.0 is an incomplete development preview, not the requested 1.0 product.

Implemented: TXT/URI import, canonical normalization and deduplication, SQLite persistence and migration backups, 200-row paging, local and HTTPS source lists with manual refresh and result history, restricted HTTPS TXT downloads, exclusive profile ownership and portable data mode.

Not implemented: proxy scanner and real protocol validation, target manager, anonymity/geolocation/rating, automated source health and refresh, HTTP/SOCKS gateway, connection/rotation/failover, Windows system proxy management, tray and complete UI/localization. These packages cannot provide proxy connectivity.

Artifacts are unsigned. FDD requires .NET 10 Windows Desktop Runtime x64; SCD includes runtime. Portable data uses the data directory beside the application; installer data uses LOCALAPPDATA/Mallstorm/ProxyHunter. Setup is per-user and preserves application data on uninstall.

Linux build, smoke tests and cross-publish passed. Windows CI result is linked below; physical Windows 10/11 testing, installation/uninstallation, UI/DPI and resource budgets remain unverified. See docs/IMPLEMENTATION_STATUS.md for acceptance gaps.
