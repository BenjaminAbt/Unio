# Checks package identities, presentation metadata and symbol pairs before upload.
# Usage: ./eng/Assert-PackageMetadata.ps1 -PackageDirectory ./artifacts -Version 4.0.0

[CmdletBinding()]
param(
  [Parameter(Mandatory, Position = 0)]
  [string] $PackageDirectory,

  [Parameter(Mandatory, Position = 1)]
  [string] $Version
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

$root = Split-Path $PSScriptRoot -Parent
$logoHash = (Get-FileHash (Join-Path $root 'res/unio.png') -Algorithm SHA256).Hash
$licenseHash = (Get-FileHash (Join-Path $root 'LICENSE') -Algorithm SHA256).Hash
$logoUrl = 'https://raw.githubusercontent.com/BenjaminAbt/Unio/main/res/unio.png'
$expected = @(
  'Unio'
  'Unio.Types'
  'Unio.Extensions'
  'Unio.Extensions.Validations'
  'Unio.Serialization.SystemTextJson'
  'Unio.Serialization.MemoryPack'
  'Unio.Persistence.EntityFrameworkCore'
  'Unio.AspNetCore'
  'Unio.Web.OpenApi'
  'Unio.Telemetry.Metrics'
  'Unio.Telemetry.OpenTelemetry'
  'Unio.Testing'
  'Unio.SourceGenerator'
  'Unio.Analyzers'
)

function Get-MetadataText([Xml.XmlNode] $Metadata, [string] $Name) {
  $node = $Metadata.SelectSingleNode("*[local-name()='$Name']")
  if ($null -ne $node) { $node.InnerText }
}

function Get-EntryHash([IO.Compression.ZipArchiveEntry] $Entry) {
  $stream = $Entry.Open()
  try { (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash } finally { $stream.Dispose() }
}

function Read-EntryText([IO.Compression.ZipArchiveEntry] $Entry) {
  $reader = [IO.StreamReader]::new($Entry.Open())
  try { $reader.ReadToEnd() } finally { $reader.Dispose() }
}

function Assert-Package([IO.FileInfo] $Path) {
  $archive = [IO.Compression.ZipFile]::OpenRead($Path.FullName)
  try {
    $manifests = @($archive.Entries | Where-Object { $_.FullName.EndsWith('.nuspec') -and -not $_.FullName.Contains('/') })
    if ($manifests.Count -ne 1) {
      throw "${Path}: expected one root manifest, found [$($manifests.FullName -join ', ')]"
    }
    [xml] $nuspec = Read-EntryText $manifests[0]
    $metadata = $nuspec.DocumentElement.SelectSingleNode("*[local-name()='metadata']")
    if ($null -eq $metadata) { throw "${Path}: missing package metadata" }

    $package = Get-MetadataText $metadata 'id'
    if ($package -cnotin $expected -or (Get-MetadataText $metadata 'version') -cne $Version) {
      throw "${Path}: unexpected package ID or version, expected a Unio package at $Version"
    }
    if ($Path.Name -cne "$package.$Version$($Path.Extension)") {
      throw "${Path}: filename does not match package ID $package and version $Version"
    }
    if ($Path.Extension -eq '.snupkg') { return $package }

    $fields = [ordered]@{
      title   = $package
      license = 'LICENSE'
      icon    = 'unio.png'
      iconUrl = $logoUrl
      readme  = 'readme.md'
    }
    foreach ($name in $fields.Keys) {
      if ((Get-MetadataText $metadata $name) -cne $fields[$name]) { throw "${Path}: expected $name to be $($fields[$name])" }
    }
    if ($metadata.SelectSingleNode("*[local-name()='license']").GetAttribute('type') -cne 'file') {
      throw "${Path}: expected the license to be a packed file"
    }
    foreach ($name in 'description', 'tags', 'authors', 'projectUrl') {
      if ([string]::IsNullOrWhiteSpace((Get-MetadataText $metadata $name))) { throw "${Path}: missing $name" }
    }
    foreach ($name in 'unio.png', 'readme.md', 'LICENSE') {
      if (@($archive.Entries | Where-Object FullName -CEQ $name).Count -ne 1) {
        throw "${Path}: expected one $name at the package root"
      }
    }
    if ((Get-EntryHash $archive.GetEntry('unio.png')) -ne $logoHash) { throw "${Path}: icon differs from res/unio.png" }
    if ((Get-EntryHash $archive.GetEntry('LICENSE')) -ne $licenseHash) { throw "${Path}: license differs from LICENSE" }

    $readme = Read-EntryText $archive.GetEntry('readme.md')
    if (-not $readme -or ($readme -split '\r\n|\r|\n')[0] -cne "# $package") {
      throw "${Path}: readme heading must match the package ID"
    }
    if (-not $readme.Contains($logoUrl)) { throw "${Path}: missing readme logo" }

    foreach ($dependency in $metadata.SelectNodes(".//*[local-name()='dependency']")) {
      $name = $dependency.GetAttribute('id')
      if ($name.StartsWith('Unio.', [StringComparison]::Ordinal) -and $name -cnotin $expected) {
        throw "${Path}: unknown Unio dependency $name"
      }
    }
    return $package
  }
  finally {
    $archive.Dispose()
  }
}

foreach ($suffix in '.nupkg', '.snupkg') {
  # File names must match the package ID, so each ID is found at most once per suffix.
  $files = @(Get-ChildItem -LiteralPath $PackageDirectory -File | Where-Object Extension -EQ $suffix)
  $found = @(foreach ($file in $files) { Assert-Package $file })
  $missing = @($expected | Where-Object { $_ -cnotin $found } | Sort-Object)
  if ($missing.Count -gt 0) { throw "Missing $suffix packages: $($missing -join ', ')" }
  "Verified $($found.Count) $suffix packages for version $Version"
}
