param([Parameter(Mandatory=$true)][int]$ProcessId, [int]$Seconds = 60, [string]$Output = 'performance.json')
$ErrorActionPreference = 'Stop'
if ($Seconds -lt 1 -or $Seconds -gt 3600) { throw 'Seconds must be 1..3600' }
$process = Get-Process -Id $ProcessId
$initialCpu = $process.TotalProcessorTime.TotalSeconds
$timer = [Diagnostics.Stopwatch]::StartNew()
$samples = for ($i=0; $i -lt $Seconds; $i++) {
    $process.Refresh()
    if ($process.HasExited) { throw 'Process exited before measurement completed' }
    [pscustomobject]@{TimeUtc=[DateTime]::UtcNow; PrivateBytes=$process.PrivateMemorySize64; WorkingSet=$process.WorkingSet64; Handles=$process.HandleCount}
    Start-Sleep -Seconds 1
}
$process.Refresh()
[pscustomobject]@{
    OS=[Environment]::OSVersion.VersionString
    LogicalCpu=[Environment]::ProcessorCount
    DurationSeconds=$timer.Elapsed.TotalSeconds
    CpuPercent=100*($process.TotalProcessorTime.TotalSeconds-$initialCpu)/$timer.Elapsed.TotalSeconds/[Environment]::ProcessorCount
    Samples=$samples
    Note='Single process measurement; include child processes separately if adapters are enabled. No forced GC or working-set changes.'
} | ConvertTo-Json -Depth 4 | Set-Content $Output
