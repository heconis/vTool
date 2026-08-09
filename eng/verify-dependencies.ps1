$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot

Push-Location $repositoryRoot
try {
    $jsonLines = & dotnet list vTool.sln package --vulnerable --include-transitive --format json
    if ($LASTEXITCODE -ne 0) {
        throw 'NuGet vulnerability audit failed to run.'
    }

    $audit = ($jsonLines -join [Environment]::NewLine) | ConvertFrom-Json
    $findings = @()
    foreach ($project in $audit.projects) {
        foreach ($framework in @($project.frameworks)) {
            if ($null -eq $framework) {
                continue
            }

            $packages = @($framework.topLevelPackages) + @($framework.transitivePackages)
            foreach ($package in $packages) {
                if ($null -eq $package) {
                    continue
                }

                $vulnerabilities = @($package.vulnerabilities | Where-Object { $null -ne $_ })
                if ($vulnerabilities.Count -gt 0) {
                    $findings += [pscustomobject]@{
                        Project = $project.path
                        Package = $package.id
                        Version = $package.resolvedVersion
                        Vulnerabilities = $vulnerabilities
                    }
                }
            }
        }
    }

    if ($findings.Count -gt 0) {
        foreach ($finding in $findings) {
            Write-Warning "Vulnerable package: $($finding.Package) $($finding.Version) in $($finding.Project)"
        }

        throw "NuGet vulnerability audit found $($findings.Count) affected package reference(s)."
    }

    Write-Output 'NuGet vulnerability audit passed.'
}
finally {
    Pop-Location
}
