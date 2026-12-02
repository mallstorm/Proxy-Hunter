# Build and package

Use .NET SDK from global.json. Windows packaging also requires Inno Setup 6 (ISCC.exe). Run `pwsh ./scripts/package.ps1` at repository root. The script restores locked dependencies, builds Release, runs the smoke executable, publishes win-x64 FDD and SCD, creates portable markers and ZIP archives, compiles the per-user setup and writes SHA256SUMS.txt. Installer uses SCD without the portable marker. CI runs the same script on Windows. Do not interpret successful compilation as manual UI or full acceptance verification.
