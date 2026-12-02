$ErrorActionPreference = 'Stop'
function Run-Dotnet { & dotnet @args; if ($LASTEXITCODE -ne 0) { throw "dotnet failed: $args" } }
[xml]$props = Get-Content "$PSScriptRoot/../Directory.Build.props"
$version = $props.Project.PropertyGroup.Version
Set-Location "$PSScriptRoot/.."
Run-Dotnet restore ProxyHunter.sln --locked-mode
Run-Dotnet build ProxyHunter.sln -c Release --no-restore
Run-Dotnet run --project tests/ProxyHunter.Smoke -c Release --no-build
foreach ($kind in @('fdd','scd')) {
    $sc = if ($kind -eq 'scd') { 'true' } else { 'false' }
    Run-Dotnet publish src/ProxyHunter.Desktop -c Release -r win-x64 --self-contained $sc -o "artifacts/portable-$kind"
    if ($kind -eq 'scd') {
        Copy-Item artifacts/portable-scd artifacts/installed-scd -Recurse -Force
    }
    Set-Content "artifacts/portable-$kind/portable.marker" ''
    Compress-Archive "artifacts/portable-$kind/*" "artifacts/ProxyHunter-$version-win-x64-portable-$kind.zip" -Force
}
$command = Get-Command ISCC.exe -ErrorAction SilentlyContinue
$iscc = if ($command) { $command.Source } else { $null }
if (!$iscc) { $candidate = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"; if (Test-Path $candidate) { $iscc = $candidate } }
if (!$iscc) { throw 'Inno Setup 6 is required for setup packaging.' }
& $iscc "/DAppVersion=$version" packaging/installer.iss
if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed.' }
Get-ChildItem artifacts -File | Where-Object Extension -in '.zip','.exe' | ForEach-Object {
    $hash = Get-FileHash $_.FullName -Algorithm SHA256
    "$($hash.Hash.ToLower())  $($_.Name)"
} | Set-Content artifacts/SHA256SUMS.txt
'Unsigned preview. Functional gaps and untested Windows scenarios: see docs/IMPLEMENTATION_STATUS.md.' | Set-Content artifacts/BUILD-REPORT.md
