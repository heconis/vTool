# Requires Windows, a Release build and a desktop session. OBS is optional.
[CmdletBinding()]
param(
    [ValidateRange(1, 3600)][int] $Seconds = 10,
    [ValidateRange(1, 1000)][int] $Rounds = 1
)

$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot 'bin\Release\net10.0-windows\VTool.OutputProbe.exe'
$dir = Join-Path $PSScriptRoot ("..\..\artifacts\output-probe\" + [guid]::NewGuid())
New-Item -ItemType Directory -Path $dir -Force | Out-Null
$log = Join-Path $dir 'output.txt'
$errors = Join-Path $dir 'errors.txt'
# A visible window is needed for OBS Game Capture to find the probe.
$probe = Start-Process -FilePath $exe -ArgumentList $Seconds,$Rounds -WindowStyle Normal -PassThru `
    -RedirectStandardOutput $log -RedirectStandardError $errors
# Retain the process handle until ExitCode is read (Windows PowerShell 5.1).
$null = $probe.Handle
Start-Sleep -Seconds 2
$target = "pid_$($probe.Id)_*engtype_3D"
$maxSamples = 4 * ($Seconds + 1) * $Rounds + 8
$measurements = @(
    Get-Counter '\GPU Engine(*)\Utilization Percentage' -SampleInterval 1 -MaxSamples $maxSamples -ErrorAction SilentlyContinue |
        ForEach-Object {
            $engines = $_.CounterSamples | Where-Object InstanceName -Like $target
            if ($engines) {
                [pscustomobject]@{
                    Time = $_.Timestamp.ToUniversalTime()
                    Load = ($engines | Measure-Object CookedValue -Sum).Sum
                }
            }
        }
)
if (!$probe.WaitForExit(1000 * ($maxSamples + 15))) { throw "Probe did not finish: $log" }
$measurements | Export-Csv (Join-Path $dir 'gpu.csv') -NoTypeInformation
if ($probe.ExitCode -ne 0 -or (Get-Content $log).Count -ne 1 + 4 * $Rounds) {
    throw "Probe failed or returned incomplete data. See $log and $errors"
}
Write-Host "Output: $dir"
Get-Content $log | Select-Object -Skip 1 | ForEach-Object {
    $row = $_ | ConvertFrom-Json
    $start = ([DateTimeOffset]$row.start).UtcDateTime
    # Each GPU value covers the preceding second. Exclude partial intervals.
    $gpu = $measurements | Where-Object {
        $elapsed = ($_.Time - $start).TotalSeconds
        $elapsed -ge 1 -and $elapsed -lt $row.duration
    } | Measure-Object Load -Average
    $row | Add-Member -NotePropertyName gpuSamples -NotePropertyValue $gpu.Count
    $row | Add-Member -NotePropertyName gpu3DPercent -NotePropertyValue $gpu.Average -PassThru
}
