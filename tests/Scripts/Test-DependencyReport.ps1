#Requires -Version 7.0
<#
.SYNOPSIS
    Validates scripts/security/dependency-report.ps1 (#11158).
.DESCRIPTION
    Runs the REAL script on a temporary repository with prepared `dotnet list` output. Pins: what counts as not
    accepted, the OR / AND reading of a licence expression, the pro/ tree, and that a missing SARIF file fails.

    Run with: pwsh tests/Scripts/Test-DependencyReport.ps1
#>

$ErrorActionPreference = "Stop"
$failures = 0

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "../..")).Path
$script = Join-Path $repoRoot "scripts/security/dependency-report.ps1"

function Assert-True {
    param([bool]$Condition, [string]$Label)
    if (-not $Condition) {
        Write-Host "FAIL: $Label" -ForegroundColor Red
        $script:failures++
    }
    else {
        Write-Host "PASS: $Label" -ForegroundColor Green
    }
}

function Write-JsonFile {
    param([string]$Path, $Value)
    New-Item -ItemType Directory -Force -Path (Split-Path $Path) | Out-Null
    $Value | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $Path
}

function Get-TestListing {
    param([hashtable]$Projects)
    @{ projects = @(foreach ($path in $Projects.Keys) { @{ path = $path; frameworks = @(@{ topLevelPackages = @($Projects[$path]) }) } }) }
}

$temp = Join-Path ([IO.Path]::GetTempPath()) "dependency-report-$([guid]::NewGuid().ToString('n'))"
$inputs = Join-Path $temp "in"
$packages = Join-Path $temp "packages"
$out = Join-Path $temp "out"
$savedSummary = $env:GITHUB_STEP_SUMMARY
$savedActions = $env:GITHUB_ACTIONS

try {
    $env:GITHUB_STEP_SUMMARY = $null
    $env:GITHUB_ACTIONS = "true"

    New-Item -ItemType Directory -Force -Path (Join-Path $temp ".github/workflows") | Out-Null
    Set-Content -LiteralPath (Join-Path $temp ".github/workflows/dependency-review.yml") -Value "          allow-licenses: MIT, Apache-2.0"

    foreach ($nuget in @{ Allowed = "MIT"; Either = "GPL-3.0 OR MIT"; Both = "MIT AND GPL-3.0"; Accepted = "MS-PL" }.GetEnumerator()) {
        $lower = $nuget.Key.ToLowerInvariant()
        New-Item -ItemType Directory -Force -Path (Join-Path $packages "$lower/1.0.0") | Out-Null
        Set-Content -LiteralPath (Join-Path $packages "$lower/1.0.0/$lower.nuspec") -Value "<package><metadata><license type=`"expression`">$($nuget.Value)</license></metadata></package>"
    }

    $all = @("Allowed", "Either", "Both", "Accepted" | ForEach-Object { @{ id = $_; resolvedVersion = "1.0.0" } })
    Write-JsonFile (Join-Path $inputs "packages.json") (Get-TestListing @{ "/repo/src/A/A.csproj" = $all; "/repo/pro/B/B.csproj" = @(@{ id = "Allowed"; resolvedVersion = "1.0.0" }) })
    Write-JsonFile (Join-Path $inputs "vulnerable.json") (Get-TestListing @{ "/repo/src/A/A.csproj" = @(@{ id = "Both"; resolvedVersion = "1.0.0"; vulnerabilities = @(@{ severity = "High"; advisoryurl = "https://x/GHSA-new" }, @{ severity = "Low"; advisoryurl = "https://x/GHSA-old" }) }) })
    Write-JsonFile (Join-Path $inputs "deprecated.json") (Get-TestListing @{ "/repo/src/A/A.csproj" = @(@{ id = "Either"; resolvedVersion = "1.0.0"; deprecationReasons = @("Legacy") }) })
    Write-JsonFile (Join-Path $inputs "outdated.json") (Get-TestListing @{ "/repo/src/A/A.csproj" = @(@{ id = "Allowed"; resolvedVersion = "1.0.0"; latestVersion = "2.0.0" }) })
    Write-JsonFile (Join-Path $temp "config/security/dependency-exceptions.json") @{
        licences = @{ "nuget:Accepted" = "test only" }; advisories = @{ "https://x/GHSA-old" = "seen" }; deprecated = @{}; semgrep = @{ "r.known:src/A.cs" = "seen" }
    }

    $result = { param($rule, $suppressed) $r = @{ ruleId = $rule; locations = @(@{ physicalLocation = @{ artifactLocation = @{ uri = "src/A.cs" }; region = @{ startLine = 3 } } }) }; if ($suppressed) { $r.suppressions = @(@{ kind = "inSource" }) }; $r }
    $sarif = Join-Path $temp "semgrep.sarif"
    Write-JsonFile $sarif @{ runs = @(@{ results = @((& $result "r.known" $false), (& $result "r.new" $false), (& $result "r.ignored" $true)) }) }

    $output = (& pwsh -NoProfile -File $script -RepoRoot $temp -InputDir $inputs -PackagesDir $packages -OutDir $out -Sarif $sarif) -join "`n"
    Assert-True ($LASTEXITCODE -eq 0) "findings do not fail the run"

    $enforced = (& pwsh -NoProfile -File $script -RepoRoot $temp -InputDir $inputs -PackagesDir $packages -OutDir $out -EnforceNuGetLicences) -join "`n"
    Assert-True ($LASTEXITCODE -eq 1 -and $enforced -match "licence: nuget:Both") "the enforcing check fails on a licence nobody accepted"
    Assert-True ($enforced -notmatch "licence: nuget:(Either|Allowed|Accepted)") "and names only that one"
    Write-JsonFile (Join-Path $inputs "clean.json") (Get-TestListing @{ "/repo/src/A/A.csproj" = @(@{ id = "Allowed"; resolvedVersion = "1.0.0" }) })
    Copy-Item (Join-Path $inputs "packages.json") (Join-Path $inputs "all.json")
    Copy-Item (Join-Path $inputs "clean.json") (Join-Path $inputs "packages.json") -Force
    & pwsh -NoProfile -File $script -RepoRoot $temp -InputDir $inputs -PackagesDir $packages -OutDir $out -EnforceNuGetLicences | Out-Null
    Assert-True ($LASTEXITCODE -eq 0) "the enforcing check passes when every licence is allowed"
    Copy-Item (Join-Path $inputs "all.json") (Join-Path $inputs "packages.json") -Force
    Assert-True ($output -match "4 components; not accepted: 1 vulnerable, 1 deprecated, 1 licences; 1 outdated; Semgrep: 1 not accepted of 2") "the one line counts what nobody accepted"
    Assert-True ($output -match "licence: nuget:Both") "AND needs both licences"
    Assert-True ($output -notmatch "licence: nuget:(Either|Allowed|Accepted)") "OR needs one, and an accepted package is not reported"
    Assert-True ($output -match "semgrep: r\.new src/A\.cs:3" -and $output -notmatch "r\.ignored") "a new Semgrep finding is named, a nosemgrep one is not"
    Assert-True ($output -match "::warning title=Dependency report::") "findings make it a warning"
    Assert-True ((Get-Content (Join-Path $out "licences.md") -Raw) -match "under pro/: 1\.") "what pro/ resolves is counted"
    $bom = Get-Content (Join-Path $out "sbom.cdx.json") -Raw | ConvertFrom-Json
    Assert-True ($bom.bomFormat -eq "CycloneDX" -and @($bom.components).Count -eq 4 -and $bom.components[0].purl -like "pkg:nuget/*@1.0.0") "the SBOM lists every component with a purl"

    & pwsh -NoProfile -File $script -RepoRoot $temp -InputDir $inputs -PackagesDir $packages -OutDir $out -Sarif (Join-Path $temp "absent.sarif") *> $null
    Assert-True ($LASTEXITCODE -ne 0) "a SARIF file that is not there fails the run"
}
finally {
    $env:GITHUB_STEP_SUMMARY = $savedSummary
    $env:GITHUB_ACTIONS = $savedActions
    Remove-Item -LiteralPath $temp -Recurse -Force -ErrorAction SilentlyContinue
}

if ($failures -gt 0) { exit 1 }
exit 0
