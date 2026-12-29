[CmdletBinding()]
param(
    [string] $Version = '4.1.0-local',
    [string] $Baseline = '3.0.4',
    [switch] $NoRestore
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$work = [IO.Directory]::CreateDirectory((Join-Path $root "artifacts/compat-$([guid]::NewGuid())")).FullName
$feed = [IO.Directory]::CreateDirectory((Join-Path $work 'packages')).FullName
$restoreOptions = @()
if ($NoRestore) { $restoreOptions += '--no-restore' }
dotnet pack (Join-Path $root 'BenjaminAbt.Unio.slnx') @restoreOptions -c Release -o $feed -p:Version=$Version -p:PackageVersion=$Version
if ($LASTEXITCODE) { throw 'Packing failed.' }

foreach ($id in 'Unio','Unio.AspNetCore','Unio.Types','Unio.Extensions') {
    $package = $id.ToLowerInvariant()
    $previous = Join-Path $work "$package.$Baseline.nupkg"
    Invoke-WebRequest "https://api.nuget.org/v3-flatcontainer/$package/$Baseline/$package.$Baseline.nupkg" -OutFile $previous
    apicompat package (Join-Path $feed "$id.$Version.nupkg") --baseline-package $previous
    if ($LASTEXITCODE) { throw "API compatibility failed for $id." }
}

# Restore exact local versions in an empty package cache, including analyzers and generator.
$references = Get-ChildItem $feed -Filter '*.nupkg' | ForEach-Object {
    $id = $_.Name.Substring(0, $_.Name.Length - ".$Version.nupkg".Length)
    '    <PackageReference Include="{0}" Version="[{1}]" />' -f $id, $Version
}
$features = Get-ChildItem $feed -Filter '*.nupkg' | ForEach-Object {
    $_.Name.Substring(0, $_.Name.Length - ".$Version.nupkg".Length).Replace('.', '_')
}
if (Test-Path (Join-Path $root 'src/Unio.AspNetCore/MinimalApi/UnioHosting.cs')) { $features += 'Unio_Hosting' }
$project = Join-Path $work 'Consumer.csproj'
@"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFrameworks>net8.0;net9.0;net10.0;net11.0</TargetFrameworks>
    <ImplicitUsings>enable</ImplicitUsings>
    <DefineConstants>$($features -join ';')</DefineConstants>
    <OutputType>Exe</OutputType>
    <RestorePackagesPath>cache</RestorePackagesPath>
    <ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="Program.cs" />
    <FrameworkReference Include="Microsoft.AspNetCore.App" />
$($references -join [Environment]::NewLine)
  </ItemGroup>
</Project>
"@ | Set-Content -LiteralPath $project
'<Project />' | Set-Content -LiteralPath (Join-Path $work 'Directory.Build.props')
'<Project />' | Set-Content -LiteralPath (Join-Path $work 'Directory.Packages.props')
@'
<configuration>
  <packageSources>
    <clear />
    <add key="local" value="packages" />
    <add key="nuget" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <clear />
    <packageSource key="local"><package pattern="Unio*" /></packageSource>
    <packageSource key="nuget"><package pattern="*" /></packageSource>
  </packageSourceMapping>
</configuration>
'@ | Set-Content -LiteralPath (Join-Path $work 'NuGet.Config')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Consumer.cs.txt') -Destination (Join-Path $work 'Program.cs')
dotnet build $project -c Release --configfile (Join-Path $work 'NuGet.Config')
if ($LASTEXITCODE) { throw 'Consumer build failed.' }
foreach ($framework in 8..11) {
    dotnet (Join-Path $work "bin/Release/net$framework.0/Consumer.dll")
    if ($LASTEXITCODE) { throw "Consumer failed on .NET $framework." }
}
