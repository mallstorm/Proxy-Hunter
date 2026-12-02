# Test report

Environment: Linux x64, .NET SDK 10.0.404. Parser smoke executable: 12 cases passed (IPv6, IDN, invalid ports, credential rejection and URI syntax). It does not test networking, Windows, WPF or performance. Windows runtime smoke and all acceptance integration/performance tests: NOT RUN.

Commands: `dotnet run --project tests/ProxyHunter.Smoke -c Release`; `dotnet build ProxyHunter.sln -c Release`. Build and packaging outcomes should be updated after execution.

Actual results: Release solution build PASS, 0 warnings and 0 errors; parser smoke PASS, 12/12 cases; framework-dependent win-x64 publish PASS on Linux. Cross-compilation does not demonstrate that the EXE runs on Windows. No self-contained build or installer. Generated EXE and ZIP are unsigned.
