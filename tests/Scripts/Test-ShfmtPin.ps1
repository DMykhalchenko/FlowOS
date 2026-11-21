#Requires -Version 7.0
<#
.SYNOPSIS
    Pins the CI's shfmt install to dev.ps1's pin (flowos-ops#2730, C).
.DESCRIPTION
    The workflow reads the shfmt version and its linux_amd64 sha256 out of dev.ps1 with two regular expressions (one copy of the pin, the way the
    gitleaks step does it) and installs that release binary instead of apt's. This runs the SAME expressions against the real dev.ps1 and the real
    workflow, so a rename in either file turns this red instead of the workflow failing on a runner, and a pin whose digest is not a sha256 is caught
    here. It does not download anything.

    Run with: pwsh tests/Scripts/Test-ShfmtPin.ps1
#>

$ErrorActionPreference = "Stop"
$failures = 0
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "../..")).Path

function Assert-True {
    param([bool]$Condition, [string]$Label)
    if (-not $Condition) { Write-Host "FAIL: $Label" -ForegroundColor Red; $script:failures++ }
    else { Write-Host "PASS: $Label" -ForegroundColor Green }
}

$dev = Join-Path $repoRoot "dev.ps1"
$workflow = Get-Content -LiteralPath (Join-Path $repoRoot ".github/workflows/ci.yml") -Raw

# The two expressions of the workflow's "Resolve shfmt version" step, verbatim.
$version = (Select-String -Path $dev -Pattern '^\$shfmtVersion = "(.+)"$').Matches[0].Groups[1].Value
$sha = (Select-String -Path $dev -Pattern '"linux_amd64" = "([0-9a-f]{64})"').Matches[0].Groups[1].Value
$arm = (Select-String -Path $dev -Pattern '"linux_arm64" = "([0-9a-f]{64})"').Matches[0].Groups[1].Value

Assert-True ($version -match '^\d+\.\d+\.\d+$') "dev.ps1 pins a shfmt version the workflow can read ($version)"
Assert-True ($sha.Length -eq 64) "dev.ps1 carries a 64-hex sha256 for linux_amd64"
Assert-True ($arm.Length -eq 64) "dev.ps1 carries a 64-hex sha256 for linux_arm64"
Assert-True ($sha -ne $arm) "the two platforms do not share one digest"

Assert-True ($workflow.Contains('^\$shfmtVersion = "(.+)"$') -and $workflow.Contains('"linux_amd64" = "([0-9a-f]{64})"')) `
    "the workflow reads the pin with the expressions this test runs"
Assert-True (-not ($workflow -match 'apt-get[^\n]*install[^\n]*shfmt')) "the workflow no longer installs shfmt with apt"
Assert-True ($workflow.Contains('sha256sum -c -')) "the workflow verifies the binary's sha256 whether it came from the cache or the download"
Assert-True ($workflow.Contains('steps.shfmt-pin.outputs.version') -and $workflow.Contains('.flowos-tooling/bin/shfmt')) `
    "the cache key is the pinned version and the path is where dev.ps1 looks for the tool"

# dev.ps1's own installer must verify too, or a local `setup` is the unverified path.
$devText = Get-Content -LiteralPath $dev -Raw
Assert-True ($devText.Contains('$shfmtSha256["${os}_${arch}"]') -and $devText.Contains('does not match its pinned sha256')) `
    "dev.ps1's Install-Shfmt checks the downloaded file against the pin and removes a mismatch"

if ($failures -gt 0) { Write-Host "`n$failures failure(s)" -ForegroundColor Red; exit 1 }
Write-Host "`nAll checks passed." -ForegroundColor Green
