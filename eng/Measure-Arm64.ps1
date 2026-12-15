[CmdletBinding()]
param([Parameter(Mandatory)][string]$Output)

$ErrorActionPreference = 'Stop'
$Output = [IO.Directory]::CreateDirectory($Output).FullName
dotnet build perf/Unio.Benchmarks -c Release -f net11.0
if ($LASTEXITCODE) { throw 'Benchmark build failed.' }
$bench = 'perf/Unio.Benchmarks/bin/Release/net11.0/Unio.Benchmarks.dll'
dotnet $bench --verify-allocations
if ($LASTEXITCODE) { throw 'Allocation regression.' }
dotnet $bench --filter '*WideUnionBenchmarks*' --exporters json --artifacts $Output
if ($LASTEXITCODE) { throw 'Benchmark run failed.' }
$report = Get-ChildItem (Join-Path $Output 'results') -Filter '*-report-full-compressed.json' | Select-Object -First 1
$data = Get-Content -Raw -LiteralPath $report.FullName | ConvertFrom-Json
$values = [ordered]@{}
foreach ($item in $data.Benchmarks) {
    if ($item.Statistics.Median -le 0) { throw "Missing sample for $($item.Method)" }
    $values[$item.Method] = $item.Statistics.Median
}
if ($values.Count -ne 9) { throw 'Expected nine wide probes.' }

./eng/Measure-Jit.ps1 | Tee-Object -FilePath (Join-Path $Output 'jit.md')
Get-ChildItem artifacts -Filter 'unio-*.asm' | Sort-Object LastWriteTime -Descending | Select-Object -First 1 | Copy-Item -Destination $Output
foreach ($sample in 'Unio.NativeAot','Unio.AspNetCore.NativeAot') {
    $out = Join-Path 'artifacts' $sample
    dotnet publish "samples/$sample" -c Release -f net11.0 -r linux-arm64 -o $out -p:OptimizationPreference=Size
    if ($LASTEXITCODE) { throw "$sample compilation failed." }
    $exe = Join-Path $out $sample
    & $exe --smoke
    if ($LASTEXITCODE) { throw "$sample smoke failed." }
    $values["$sample bytes"] = (Get-Item $exe).Length
}
$values | ConvertTo-Json | Set-Content (Join-Path $Output 'measurements.json')
