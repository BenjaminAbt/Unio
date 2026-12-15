# Run after building Unio.Benchmarks in Release for net11.0.
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$benchmarks = Join-Path $root 'perf/Unio.Benchmarks/bin/Release/net11.0/Unio.Benchmarks.dll'
$directory = [IO.Directory]::CreateDirectory((Join-Path $root 'artifacts'))
$listing = Join-Path $directory.FullName "unio-$([guid]::NewGuid()).asm"
$settings = @{
    DOTNET_TieredCompilation = '0'
    DOTNET_JitDisasm = '*'
    DOTNET_JitDisasmAssemblies = 'Unio Unio.Benchmarks'
    DOTNET_JitStdOutFile = $listing
}
$previous = @{}
try {
    foreach ($key in $settings.Keys) {
        $previous[$key] = [Environment]::GetEnvironmentVariable($key)
        [Environment]::SetEnvironmentVariable($key, $settings[$key])
    }
    dotnet $benchmarks --verify-jit
    if ($LASTEXITCODE -ne 0) { throw 'Wide union probes failed.' }
}
finally {
    foreach ($key in $previous.Keys) {
        [Environment]::SetEnvironmentVariable($key, $previous[$key])
    }
}

"Disassembly saved to $listing"
'| Method | Bytes | PGO inlinees | Single block inlinees | Inlinees without PGO |'
'| --- | ---: | ---: | ---: | ---: |'
$method = $null
$count = 0
foreach ($line in [IO.File]::ReadLines($listing)) {
    if ($line -match '^; Assembly listing for method ') {
        $method = $null
        $pgo = $single = $without = 0
        if ($line -match 'WideUnionBenchmarks:((?:Create|MapHit|MapMiss|Pick|Equals|Hash|Read)\d+)\(') {
            $method = $Matches[1]
        }
        elseif ($line -match 'Unio\.Unio.20\[.*\]:MapT6\[int\]\(') {
            $method = 'MapT6<int>'
        }
    }
    elseif ($line -match '^; (\d+) inlinees with PGO data; (\d+) single block inlinees; (\d+) inlinees without PGO data') {
        $pgo, $single, $without = $Matches[1], $Matches[2], $Matches[3]
    }
    elseif ($method -and $line -match '^; Total bytes of code (\d+)') {
        "| $method | $($Matches[1]) | $pgo | $single | $without |"
        $count++
    }
}
if (!$count) { throw 'No separate probe bodies found in the JIT listing.' }
