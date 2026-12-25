# SPDX-License-Identifier: Apache-2.0
#Requires -Version 7.0
<#
.SYNOPSIS
    The weekly dependency report: CycloneDX SBOM, NuGet package report, licence check, one summary line (#11158).
.DESCRIPTION
    Report only. A finding never fails the run; a report that could not be read does.

    NuGet packages are what `dotnet list package --include-transitive` resolves for the solution, their licences
    come from the restored .nuspec files; npm packages come from package-lock.json. The licence allow-list is the
    one dependency-review.yml enforces on pull requests, read from that file. A finding that was looked at and
    accepted is named, with its reason, in config/security/dependency-exceptions.json.

    Needs a restored solution. -InputDir takes the four `dotnet list` JSON files instead of running them
    (packages, vulnerable, deprecated, outdated), which is how tests/Scripts/Test-DependencyReport.ps1 runs it.

    -EnforceNuGetLicences is the one check that blocks (#13468, `./dev.ps1 ci`): it judges the licences of the
    NuGet packages alone and exits 1 on one that is neither allowed nor accepted. dependency-review.yml cannot
    do that half: GitHub's dependency graph carries no licence for a NuGet package.
.EXAMPLE
    pwsh scripts/security/dependency-report.ps1
#>
param(
    [string]$RepoRoot,
    [string]$OutDir,
    [string]$InputDir,
    [string]$PackagesDir,
    [string]$Sarif,
    [switch]$EnforceNuGetLicences
)

$ErrorActionPreference = "Stop"
if (-not $RepoRoot) { $RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "../..")).Path }
if (-not $OutDir) { $OutDir = Join-Path $RepoRoot "artifacts/dependencies" }
# A machine can restore into more than one folder (NUGET_PACKAGES, the repo-local one, the user's), so each package is looked up in all.
$packageDirs = if ($PackagesDir) { @($PackagesDir) }
else {
    @($env:NUGET_PACKAGES, (Join-Path $RepoRoot ".flowos-tooling/nuget/packages"), (Join-Path $HOME ".nuget/packages")) |
        Where-Object { $_ -and (Test-Path -LiteralPath $_) }
}
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

function Get-DotnetList {
    param([string]$Name, [string[]]$Switches)

    if ($InputDir) {
        $text = Get-Content -LiteralPath (Join-Path $InputDir "$Name.json") -Raw
    }
    else {
        $text = (& dotnet list (Join-Path $RepoRoot "FlowOS.sln") package --include-transitive --format json @Switches) -join "`n"
        if ($LASTEXITCODE -ne 0) { throw "dotnet list package ($Name) failed: $text" }
    }

    $report = $text | ConvertFrom-Json -AsHashtable
    if (-not $report.ContainsKey("projects")) { throw "dotnet list package ($Name) returned no projects." }
    return $report
}

# One row per (id, version), with the source trees that resolve it and the raw entry of the first project.
function Get-ListedPackages {
    param($Report)

    $found = [ordered]@{}
    foreach ($project in $Report.projects) {
        $tree = if (($project.path -replace '\\', '/') -match '/pro/') { "pro" } else { "core" }
        foreach ($framework in @($project.frameworks)) {
            foreach ($kind in "topLevelPackages", "transitivePackages") {
                foreach ($package in @($framework.$kind)) {
                    if (-not $package) { continue }
                    $key = "$($package.id)@$($package.resolvedVersion)"
                    if (-not $found.Contains($key)) {
                        $found[$key] = @{ id = $package.id; version = $package.resolvedVersion; entry = $package; trees = @{} }
                    }
                    $found[$key].trees[$tree] = $true
                }
            }
        }
    }
    return @($found.Values | Sort-Object { $_.id }, { $_.version })
}

function Get-NuGetLicense {
    param([string]$Id, [string]$Version)

    $lower = $Id.ToLowerInvariant()
    $nuspec = $packageDirs | ForEach-Object { Join-Path $_ "$lower/$($Version.ToLowerInvariant())/$lower.nuspec" } |
        Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if (-not $nuspec) { return $null }
    [xml]$xml = Get-Content -LiteralPath $nuspec -Raw
    $metadata = $xml.package.metadata
    if ($metadata.license -and $metadata.license.type -eq "expression") { return [string]$metadata.license.InnerText }
    if ($metadata.license) { return "file: $($metadata.license.InnerText)" }
    if ($metadata.licenseUrl) { return "url: $($metadata.licenseUrl)" }
    return $null
}

function Get-NpmPackages {
    $lockPath = Join-Path $RepoRoot "package-lock.json"
    if (-not (Test-Path -LiteralPath $lockPath)) { return @() }
    $lock = Get-Content -LiteralPath $lockPath -Raw | ConvertFrom-Json -AsHashtable
    $found = [ordered]@{}
    foreach ($path in $lock.packages.Keys) {
        if (-not $path) { continue }
        $item = $lock.packages[$path]
        $name = $path -replace '^.*node_modules/', ''
        $license = $item.license
        # Older entries of the lock carry no licence; the installed package does (`npm ci`).
        $manifest = Join-Path $RepoRoot "$path/package.json"
        if (-not $license -and (Test-Path -LiteralPath $manifest)) {
            $installed = Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json -AsHashtable
            $license = $installed.license
            if (-not $license -and $installed.licenses) { $license = @($installed.licenses | ForEach-Object { $_.type }) -join " OR " }
        }
        $found["$name@$($item.version)"] = @{ id = $name; version = $item.version; license = $license }
    }
    return @($found.Values | Sort-Object { $_.id }, { $_.version })
}

# `A OR B` needs one allowed alternative, `A AND B` needs both.
function Test-LicenseAllowed {
    param([string]$Expression, [string[]]$Allowed)

    if (-not $Expression) { return $false }
    foreach ($alternative in (($Expression -replace '[()]', '') -split '\s+OR\s+')) {
        $refused = @($alternative -split '\s+AND\s+' | Where-Object { $_.Trim() -notin $Allowed })
        if ($refused.Count -eq 0) { return $true }
    }
    return $false
}

$workflow = Get-Content -LiteralPath (Join-Path $RepoRoot ".github/workflows/dependency-review.yml")
$allowLine = @($workflow | Where-Object { $_ -match '^\s*allow-licenses:\s*(.+)$' })
if ($allowLine.Count -ne 1) { throw "dependency-review.yml must hold exactly one allow-licenses line." }
$allowed = @(($allowLine[0] -replace '^\s*allow-licenses:\s*', '') -split '\s*,\s*' | ForEach-Object { $_.Trim() })

$exceptions = Get-Content -LiteralPath (Join-Path $RepoRoot "config/security/dependency-exceptions.json") -Raw | ConvertFrom-Json -AsHashtable

$packages = Get-ListedPackages (Get-DotnetList -Name "packages" -Switches @())
if ($packages.Count -eq 0) { throw "dotnet list package resolved no package; is the solution restored?" }

$components = [System.Collections.Generic.List[object]]::new()
foreach ($package in $packages) {
    $components.Add(@{ ecosystem = "nuget"; id = $package.id; version = $package.version; license = (Get-NuGetLicense $package.id $package.version); trees = @($package.trees.Keys | Sort-Object) })
}
if ($EnforceNuGetLicences) {
    $refused = @($components | Where-Object { -not (Test-LicenseAllowed $_.license $allowed) -and -not $exceptions.licences.ContainsKey("nuget:$($_.id)") })
    Write-Host "NuGet licences: $($components.Count) packages, $($refused.Count) not accepted"
    foreach ($c in $refused) { Write-Host "  licence: nuget:$($c.id) $($c.version) $($c.license ?? 'unknown')" }
    if ($refused.Count -gt 0) {
        Write-Host "Allowed: $($allowed -join ', ') (.github/workflows/dependency-review.yml). Keep the previous version, or accept the licence with its reason in config/security/dependency-exceptions.json."
        exit 1
    }
    exit 0
}
foreach ($package in (Get-NpmPackages)) {
    $components.Add(@{ ecosystem = "npm"; id = $package.id; version = $package.version; license = $package.license; trees = @("core") })
}

# --- SBOM ---------------------------------------------------------------------------------------
$bom = [ordered]@{
    bomFormat   = "CycloneDX"
    specVersion = "1.5"
    version     = 1
    metadata    = [ordered]@{ component = [ordered]@{ type = "application"; name = "FlowOS" } }
    components  = @(foreach ($c in $components) {
            $name = if ($c.ecosystem -eq "npm") { $c.id -replace '^@', '%40' } else { $c.id }
            $entry = [ordered]@{ type = "library"; name = $c.id; version = $c.version; purl = "pkg:$($c.ecosystem)/$name@$($c.version)" }
            if ($c.license -and $c.license -notmatch '^(url|file): ') { $entry.licenses = @(@{ expression = $c.license }) }
            $entry
        })
}
$bom | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $OutDir "sbom.cdx.json")

# --- Licences -----------------------------------------------------------------------------------
$outside = @($components | Where-Object { -not (Test-LicenseAllowed $_.license $allowed) })
$newLicences = @($outside | Where-Object { -not $exceptions.licences.ContainsKey("$($_.ecosystem):$($_.id)") })
$pro = @($components | Where-Object { $_.trees -contains "pro" })

$md = @("# Dependency licences", "", "Allowed: $($allowed -join ', ')", "", "Components: $($components.Count); resolved by a project under pro/: $($pro.Count).", "", "## Outside the list", "")
$md += "| Package | Version | Licence | Tree | Accepted because |"
$md += "|---|---|---|---|---|"
foreach ($c in $outside) {
    $reason = $exceptions.licences["$($c.ecosystem):$($c.id)"]
    $md += "| $($c.ecosystem):$($c.id) | $($c.version) | $($c.license ?? 'unknown') | $($c.trees -join ', ') | $($reason ?? '**not accepted**') |"
}
$md | Set-Content -LiteralPath (Join-Path $OutDir "licences.md")

# --- Vulnerable, deprecated, outdated ------------------------------------------------------------
$vulnerable = @(foreach ($p in (Get-ListedPackages (Get-DotnetList -Name "vulnerable" -Switches @("--vulnerable")))) {
        foreach ($v in @($p.entry.vulnerabilities)) {
            if ($v) { @{ id = $p.id; version = $p.version; severity = $v.severity; advisory = $v.advisoryurl; reason = $exceptions.advisories[$v.advisoryurl] } }
        }
    })
$deprecated = @(foreach ($p in (Get-ListedPackages (Get-DotnetList -Name "deprecated" -Switches @("--deprecated")))) {
        if ($p.entry.deprecationReasons) {
            @{ id = $p.id; version = $p.version; why = @($p.entry.deprecationReasons) -join ", "; instead = $p.entry.alternativePackage.id; reason = $exceptions.deprecated[$p.id] }
        }
    })
$outdated = @(Get-ListedPackages (Get-DotnetList -Name "outdated" -Switches @("--outdated")) |
        Where-Object { $_.entry.latestVersion -and $_.entry.latestVersion -ne $_.version })

$md = @("# NuGet packages", "", "## Vulnerable", "", "| Package | Version | Severity | Advisory | Accepted because |", "|---|---|---|---|---|")
$md += foreach ($r in $vulnerable) { "| $($r.id) | $($r.version) | $($r.severity) | $($r.advisory) | $($r.reason ?? '**not accepted**') |" }
$md += @("", "## Deprecated", "", "| Package | Version | Why | Instead | Accepted because |", "|---|---|---|---|---|")
$md += foreach ($r in $deprecated) { "| $($r.id) | $($r.version) | $($r.why) | $($r.instead) | $($r.reason ?? '**not accepted**') |" }
$md += @("", "## Outdated", "", "| Package | Resolved | Latest |", "|---|---|---|")
$md += foreach ($p in $outdated) { "| $($p.id) | $($p.version) | $($p.entry.latestVersion) |" }
$md | Set-Content -LiteralPath (Join-Path $OutDir "packages.md")

# --- Semgrep -------------------------------------------------------------------------------------
# The scan is another step's; here its findings join the one line. A named SARIF file that is not there is a week that did not scan.
$semgrep = @()
if ($Sarif) {
    $scan = Get-Content -LiteralPath $Sarif -Raw | ConvertFrom-Json -AsHashtable
    $semgrep = @(foreach ($run in $scan.runs) {
            foreach ($result in @($run.results)) {
                # `nosemgrep` in the code arrives as a suppressed result.
                if (-not $result -or $result.suppressions) { continue }
                $path = $result.locations[0].physicalLocation.artifactLocation.uri
                @{ rule = $result.ruleId; path = $path; line = $result.locations[0].physicalLocation.region.startLine; reason = $exceptions.semgrep["$($result.ruleId):$path"] }
            }
        })
}

# --- One line ------------------------------------------------------------------------------------
$newVulnerable = @($vulnerable | Where-Object { -not $_.reason })
$newDeprecated = @($deprecated | Where-Object { -not $_.reason })
$summary = "Dependencies: $($components.Count) components; not accepted: $($newVulnerable.Count) vulnerable, $($newDeprecated.Count) deprecated, $($newLicences.Count) licences; $($outdated.Count) outdated"
$newSemgrep = @($semgrep | Where-Object { -not $_.reason })
if ($Sarif) { $summary += "; Semgrep: $($newSemgrep.Count) not accepted of $($semgrep.Count)" }
Write-Host $summary
foreach ($r in $newVulnerable) { Write-Host "  vulnerable: $($r.id) $($r.version) $($r.severity) $($r.advisory)" }
foreach ($r in $newDeprecated) { Write-Host "  deprecated: $($r.id) $($r.version) $($r.why)" }
foreach ($c in $newLicences) { Write-Host "  licence: $($c.ecosystem):$($c.id) $($c.version) $($c.license ?? 'unknown')" }

foreach ($r in $newSemgrep) { Write-Host "  semgrep: $($r.rule) $($r.path):$($r.line)" }

if ($env:GITHUB_STEP_SUMMARY) { Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Value $summary }
if ($env:GITHUB_ACTIONS) {
    $level = if ($newVulnerable -or $newDeprecated -or $newLicences -or $newSemgrep) { "warning" } else { "notice" }
    Write-Host "::$level title=Dependency report::$summary"
}
exit 0
