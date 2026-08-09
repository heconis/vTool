param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$')]
    [string]$Version,

    [string]$Configuration = 'Release',

    [string]$OutputRoot = 'artifacts\product-release',

    [string]$ReleaseNotesPath
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$resolvedOutputRoot = [System.IO.Path]::GetFullPath((Join-Path $repositoryRoot $OutputRoot))
$publishDirectory = Join-Path $resolvedOutputRoot 'publish'
$releaseDirectory = Join-Path $resolvedOutputRoot 'Releases'
$resolvedArtifacts = [System.IO.Path]::GetFullPath((Join-Path $repositoryRoot 'artifacts'))

if (-not $resolvedOutputRoot.StartsWith($resolvedArtifacts + [System.IO.Path]::DirectorySeparatorChar, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "OutputRoot must be inside the repository artifacts directory."
}

if (Test-Path -LiteralPath $resolvedOutputRoot) {
    Remove-Item -LiteralPath $resolvedOutputRoot -Recurse -Force
}

New-Item -ItemType Directory -Path $publishDirectory -Force | Out-Null
New-Item -ItemType Directory -Path $releaseDirectory -Force | Out-Null

Push-Location $repositoryRoot
try {
    dotnet tool restore
    if ($LASTEXITCODE -ne 0) { throw 'dotnet tool restore failed.' }

    dotnet restore 'src\VTool.App\VTool.App.csproj' --runtime win-x64
    if ($LASTEXITCODE -ne 0) { throw 'dotnet restore failed.' }

    dotnet publish 'src\VTool.App\VTool.App.csproj' `
        --configuration $Configuration `
        --runtime win-x64 `
        --self-contained true `
        --no-restore `
        --output $publishDirectory `
        -p:Version=$Version
    if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }

    $publishedExecutable = Join-Path $publishDirectory 'vTool.exe'
    $versionInfo = (Get-Item -LiteralPath $publishedExecutable).VersionInfo
    if ($versionInfo.ProductName -ne 'vTool') {
        throw "Published executable has unexpected product name: $($versionInfo.ProductName)"
    }
    if ($versionInfo.ProductVersion -ne $Version) {
        throw "Published executable has unexpected product version: $($versionInfo.ProductVersion)"
    }

    $packArguments = @(
        'pack',
        '--packId', 'heconis.vTool',
        '--packVersion', $Version,
        '--packTitle', 'vTool',
        '--packDir', $publishDirectory,
        '--mainExe', 'vTool.exe',
        '--runtime', 'win11-x64',
        '--outputDir', $releaseDirectory
    )
    if (-not [string]::IsNullOrWhiteSpace($ReleaseNotesPath)) {
        $resolvedNotes = [System.IO.Path]::GetFullPath((Join-Path $repositoryRoot $ReleaseNotesPath))
        $packArguments += @('--releaseNotes', $resolvedNotes)
    }

    & dotnet tool run vpk @packArguments
    if ($LASTEXITCODE -ne 0) { throw 'Velopack packaging failed.' }

    $generatedSetup = Get-ChildItem -LiteralPath $releaseDirectory -Filter '*-Setup.exe' |
        Select-Object -First 1
    if ($null -eq $generatedSetup) { throw 'Velopack did not produce an installer.' }
    Copy-Item -LiteralPath $generatedSetup.FullName -Destination (Join-Path $releaseDirectory 'vTool-Setup.exe')

    $checksumPath = Join-Path $releaseDirectory 'SHA256SUMS.txt'
    $checksumLines = Get-ChildItem -LiteralPath $releaseDirectory -File |
        Where-Object { $_.Name -ne 'SHA256SUMS.txt' } |
        Sort-Object Name |
        ForEach-Object {
            $hash = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
            "$hash  $($_.Name)"
        }
    [System.IO.File]::WriteAllLines($checksumPath, $checksumLines, [System.Text.UTF8Encoding]::new($false))

    & (Join-Path $PSScriptRoot 'verify-release.ps1') `
        -Version $Version `
        -ReleaseDirectory $releaseDirectory
}
finally {
    Pop-Location
}

Write-Output "Release artifacts: $releaseDirectory"
