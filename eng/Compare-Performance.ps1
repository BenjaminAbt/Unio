[CmdletBinding()]
param([Parameter(Mandatory)][string]$Baseline, [Parameter(Mandatory)][string]$Candidate)

$ErrorActionPreference = 'Stop'
$before = Get-Content -Raw (Join-Path $Baseline 'measurements.json') | ConvertFrom-Json -AsHashtable
$after = Get-Content -Raw (Join-Path $Candidate 'measurements.json') | ConvertFrom-Json -AsHashtable
$failures = @()
'| Metric | Baseline | Candidate | Change |'
'| --- | ---: | ---: | ---: |'
foreach ($name in $before.Keys) {
    if ($before[$name] -le 0 -or $after[$name] -le 0) { throw "Missing or invalid $name" }
    $delta = $after[$name] - $before[$name]
    $change = $delta / $before[$name]
    '| {0} | {1:F3} | {2:F3} | {3:P1} |' -f $name, $before[$name], $after[$name], $change
    if ($name.EndsWith(' bytes')) {
        if ($change -gt 0.05) { $failures += $name }
    } elseif ($change -gt 0.25 -and $delta -gt 1.0) {
        $failures += $name
    }
}
if ($failures.Count) { throw "Regressions require review in $($failures -join ', ')" }
