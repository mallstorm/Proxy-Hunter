# Proxy Hunter (early development)

This repository currently contains an **incomplete 0.1.0 prototype**, not the requested Proxy Hunter 1.0. It can import local TXT endpoint lists, normalize and deduplicate them in memory. Imported entries are not tested, stored persistently, or used for network traffic. Credentials and unsupported URI components are rejected. Input is limited to 4 MiB and 20,000 unique entries.

The Windows WPF application requires the .NET 10 Windows Desktop runtime for the framework-dependent build. On Windows with .NET 10 SDK:

```powershell
dotnet build ProxyHunter.sln -c Release
dotnet run --project tests/ProxyHunter.Smoke -c Release
dotnet run --project src/ProxyHunter.Desktop -c Release
```

Select a protocol hint for bare `host:port` entries; URI schemes override it. See [implementation status](docs/IMPLEMENTATION_STATUS.md) for blockers and missing features. Do not use this prototype to manage system proxy settings; it contains no such functionality.
