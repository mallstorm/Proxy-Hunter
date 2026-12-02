# Proxy Hunter (early development)

This repository currently contains an **incomplete 0.2.0 preview**, not the requested Proxy Hunter 1.0. It can import local TXT endpoint lists, normalize and deduplicate them in a local SQLite catalog. Imported entries are not tested or used for network traffic. Local TXT files can also be saved as sources and manually re-imported; HTTPS TXT sources can be saved and manually imported with strict address and size limits, without redirects or background refresh; saved URLs cannot contain query parameters or credentials, and must not contain secrets in their paths; removing a source leaves the file and imported endpoints intact. The catalog is stored under `%LOCALAPPDATA%\Mallstorm\ProxyHunter` and read in pages of 200 entries. Credentials and unsupported URI components are rejected. Input is limited to 4 MiB and 20,000 unique entries.

The Windows WPF application requires the .NET 10 Windows Desktop runtime for the framework-dependent build. On Windows with .NET 10 SDK:

```powershell
dotnet build ProxyHunter.sln -c Release
dotnet run --project tests/ProxyHunter.Smoke -c Release
dotnet run --project src/ProxyHunter.Desktop -c Release
```

Select a protocol hint for bare `host:port` entries; URI schemes override it. See [implementation status](docs/IMPLEMENTATION_STATUS.md) for blockers and missing features. Do not use this prototype to manage system proxy settings; it contains no such functionality.

Windows development preview: https://github.com/mallstorm/Proxy-Hunter/releases/tag/v0.2.0-preview-46965560584

Current branch additionally contains an initial selected-endpoint checker: enter an authorized HTTP/HTTPS Test Target and its exact expected body, select a catalog row, and check it. Direct baseline must match before the proxied request runs. Results are displayed but are not yet saved; full scan scheduling, gateway and Windows proxy are still absent. The published preview above predates this checker.
