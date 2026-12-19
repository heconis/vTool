param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$')]
    [string]$Version,

    [string]$ReleaseDirectory = 'artifacts\product-release\Releases'
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$resolvedReleaseDirectory = if ([System.IO.Path]::IsPathRooted($ReleaseDirectory)) {
    [System.IO.Path]::GetFullPath($ReleaseDirectory)
}
else {
    [System.IO.Path]::GetFullPath((Join-Path $repositoryRoot $ReleaseDirectory))
}
$resolvedArtifacts = [System.IO.Path]::GetFullPath((Join-Path $repositoryRoot 'artifacts'))

if (-not $resolvedReleaseDirectory.StartsWith(
        $resolvedArtifacts + [System.IO.Path]::DirectorySeparatorChar,
        [System.StringComparison]::OrdinalIgnoreCase)) {
    throw 'ReleaseDirectory must be inside the repository artifacts directory.'
}

if (-not (Test-Path -LiteralPath $resolvedReleaseDirectory -PathType Container)) {
    throw "Release directory does not exist: $resolvedReleaseDirectory"
}

$packageName = "heconis.vTool-$Version-full.nupkg"
$requiredFiles = @(
    'assets.win.json',
    $packageName,
    'heconis.vTool-win-Portable.zip',
    'heconis.vTool-win-Setup.exe',
    'RELEASES',
    'releases.win.json',
    'SHA256SUMS.txt',
    'vTool-Setup.exe'
)

foreach ($name in $requiredFiles) {
    $path = Join-Path $resolvedReleaseDirectory $name
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Required release file is missing: $name"
    }
}

$checksumPath = Join-Path $resolvedReleaseDirectory 'SHA256SUMS.txt'
$checksums = [System.Collections.Generic.Dictionary[string, string]]::new(
    [System.StringComparer]::OrdinalIgnoreCase)
foreach ($line in Get-Content -LiteralPath $checksumPath -Encoding utf8) {
    $match = [regex]::Match($line, '^([0-9a-fA-F]{64})  ([^\\/]+)$')
    if (-not $match.Success) {
        throw "Invalid SHA256SUMS line: $line"
    }

    $fileName = $match.Groups[2].Value
    if ($checksums.ContainsKey($fileName)) {
        throw "Duplicate SHA256SUMS entry: $fileName"
    }

    $checksums.Add($fileName, $match.Groups[1].Value.ToLowerInvariant())
}

$releaseFiles = Get-ChildItem -LiteralPath $resolvedReleaseDirectory -File |
    Where-Object { $_.Name -ne 'SHA256SUMS.txt' }
foreach ($file in $releaseFiles) {
    if (-not $checksums.ContainsKey($file.Name)) {
        throw "SHA256SUMS does not include: $($file.Name)"
    }

    $actualHash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actualHash -ne $checksums[$file.Name]) {
        throw "SHA-256 does not match: $($file.Name)"
    }
}

foreach ($name in $checksums.Keys) {
    if (-not (Test-Path -LiteralPath (Join-Path $resolvedReleaseDirectory $name) -PathType Leaf)) {
        throw "SHA256SUMS references a missing file: $name"
    }
}

$generatedSetupHash = (Get-FileHash -LiteralPath (
        Join-Path $resolvedReleaseDirectory 'heconis.vTool-win-Setup.exe') -Algorithm SHA256).Hash
$friendlySetupHash = (Get-FileHash -LiteralPath (
        Join-Path $resolvedReleaseDirectory 'vTool-Setup.exe') -Algorithm SHA256).Hash
if ($generatedSetupHash -ne $friendlySetupHash) {
    throw 'The friendly installer copy differs from the Velopack-generated installer.'
}

$releaseManifest = Get-Content -LiteralPath (
    Join-Path $resolvedReleaseDirectory 'releases.win.json') -Raw -Encoding utf8 |
    ConvertFrom-Json
$fullAsset = $releaseManifest.Assets |
    Where-Object { $_.Type -eq 'Full' -and $_.Version -eq $Version } |
    Select-Object -First 1
if ($null -eq $fullAsset -or $fullAsset.PackageId -cne 'heconis.vTool' -or $fullAsset.FileName -cne $packageName) {
    throw "releases.win.json does not describe $packageName."
}

$packagePath = Join-Path $resolvedReleaseDirectory $packageName
$packageFile = Get-Item -LiteralPath $packagePath
$packageHash = (Get-FileHash -LiteralPath $packagePath -Algorithm SHA256).Hash
if ($fullAsset.Size -ne $packageFile.Length -or $fullAsset.SHA256 -ne $packageHash) {
    throw 'releases.win.json size or SHA-256 does not match the full package.'
}

$legacyHash = (Get-FileHash -LiteralPath $packagePath -Algorithm SHA1).Hash
$legacyLines = Get-Content -LiteralPath (Join-Path $resolvedReleaseDirectory 'RELEASES') -Encoding utf8
if ($fullAsset.SHA1 -ne $legacyHash -or @($legacyLines) -notcontains "$legacyHash $packageName $($packageFile.Length)") {
    throw 'RELEASES or manifest SHA-1 does not match the full package.'
}

$assets = Get-Content -LiteralPath (Join-Path $resolvedReleaseDirectory 'assets.win.json') -Raw -Encoding utf8 |
    ConvertFrom-Json
$expectedAssets = @{
    Installer = 'heconis.vTool-win-Setup.exe'
    Full = $packageName
    Portable = 'heconis.vTool-win-Portable.zip'
}
foreach ($type in $expectedAssets.Keys) {
    $entries = @($assets | Where-Object { $_.Type -ceq $type })
    if ($entries.Count -ne 1 -or $entries[0].RelativeFileName -cne $expectedAssets[$type]) {
        throw "Unexpected $type entry in assets.win.json."
    }
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [System.IO.Compression.ZipFile]::OpenRead($packagePath)
try {
    $requiredPackageEntries = @(
        'lib/app/LICENSE.txt',
        'lib/app/PRIVACY.txt',
        'lib/app/THIRD_PARTY_NOTICES.txt',
        'lib/app/sq.version',
        'lib/app/vTool.exe'
    )
    foreach ($entryName in $requiredPackageEntries) {
        if ($null -eq $archive.GetEntry($entryName)) {
            throw "Release package entry is missing: $entryName"
        }
    }

    $versionEntry = $archive.GetEntry('lib/app/sq.version')
    $reader = [System.IO.StreamReader]::new($versionEntry.Open())
    try {
        [xml]$versionMetadata = $reader.ReadToEnd()
    }
    finally {
        $reader.Dispose()
    }

    $metadata = $versionMetadata.package.metadata
    if ($metadata.id -ne 'heconis.vTool' `
            -or $metadata.version -ne $Version `
            -or $metadata.mainExe -ne 'vTool.exe' `
            -or $metadata.rid -ne 'win-x64' `
            -or $metadata.osMinVersion -ne '11') {
        throw 'sq.version contains unexpected product, version, executable, runtime, or OS metadata.'
    }

    $forbiddenEntries = $archive.Entries |
        Where-Object {
            $_.FullName -match '(?i)(^|/)legacy/' `
                -or $_.FullName -match '(?i)\.pdb$' `
                -or $_.FullName -match '(?i)(^|/)settings\.db$'
        }
    if ($forbiddenEntries) {
        throw "Release package contains forbidden development or user data: $($forbiddenEntries.FullName -join ', ')"
    }
}
finally {
    $archive.Dispose()
}

Write-Output "Verified vTool release $Version at $resolvedReleaseDirectory"
