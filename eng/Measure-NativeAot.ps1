# Report complete process time including startup, smoke checks and shutdown.
[CmdletBinding()]
param([Parameter(Mandatory)][string] $OutputDirectory)

$ErrorActionPreference = 'Stop'
$extension = if ($IsWindows) { '.exe' } else { '' }
'| Native smoke app | File bytes | Median process time (ms, 5 runs) |'
'| --- | ---: | ---: |'
foreach ($app in @(
    @{ Path = 'core/Unio.NativeAot'; Arguments = @() },
    @{ Path = 'http/Unio.AspNetCore.NativeAot'; Arguments = @('--smoke') }
)) {
    $file = Get-Item -LiteralPath (Join-Path $OutputDirectory ($app.Path + $extension))
    $arguments = $app.Arguments
    $samples = foreach ($iteration in 1..5) {
        $timer = [System.Diagnostics.Stopwatch]::StartNew()
        & $file.FullName @arguments | Out-Null
        $timer.Stop()
        if ($LASTEXITCODE -ne 0) { throw "$($file.Name) failed with exit code $LASTEXITCODE" }
        $timer.Elapsed.TotalMilliseconds
    }
    $median = ($samples | Sort-Object)[2]
    '| {0} | {1} | {2:F2} |' -f $file.Name, $file.Length, $median
}
