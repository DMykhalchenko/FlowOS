#Requires -Version 7.0
<#
.SYNOPSIS
    Regression test for FlowOS#5087 — a machine that just ran `./dev.ps1 setup` could not pass
    `./dev.ps1 ci`, because `setup` installed none of the three tools the lint steps require
    unconditionally (PSScriptAnalyzer, shellcheck, shfmt), and the two it did attempt (yamllint,
    ruff, via pipx) degraded to a Yellow warning and a silent `return` on a host where pipx itself
    could not be installed sudo-free — so `setup` still printed "completed successfully".
.DESCRIPTION
    `dev.ps1` cannot be dot-sourced directly (its trailing `switch ($Stage)` block runs
    immediately), so this extracts and evaluates two pieces of it in isolation via the PowerShell
    AST, the same way tests/Scripts/Test-CliToolProvisioning.ps1 dot-sources the real
    scripts/tooling/*.ps1 rather than re-implementing its logic:

      1. Structural coverage — Invoke-Setup installs a tool for every one of the five ci-required
         tools, so a future edit that adds a new blocking lint tool without also adding it to
         Invoke-Setup regresses this test rather than shipping silently (the exact shape of #5087).
      2. Resolve-FlowOSTool's lookup order — a repo-local install must be checked, and returned,
         BEFORE falling back to PATH, which is the mechanism that makes an install land where the
         lint steps look for it. Checked structurally rather than by evaluating the extracted
         function (PSScriptAnalyzer correctly flags Invoke-Expression of dynamic text as
         unauditable, and it would be here too: the function closes over the caller's $repoRoot,
         which is exactly the kind of dependency the rule can't see through).

    Run with: pwsh tests/Scripts/Test-DevSetupToolCoverage.ps1
#>

$ErrorActionPreference = "Stop"
$failures = 0

$repoRootPath = (Resolve-Path (Join-Path $PSScriptRoot "../..")).Path
$devPs1Path = Join-Path $repoRootPath "dev.ps1"

function Assert-True {
    param([bool]$Condition, [string]$Label)
    if ($Condition) {
        Write-Host "PASS: $Label" -ForegroundColor Green
    }
    else {
        Write-Host "FAIL: $Label" -ForegroundColor Red
        $script:failures++
    }
}

function Assert-Equal {
    param($Expected, $Actual, [string]$Label)
    Assert-True ($Expected -eq $Actual) "$Label (expected '$Expected', got '$Actual')"
}

function Get-FunctionBodyText {
    param([string]$FunctionName)
    $tokens = $null
    $parseErrors = $null
    $ast = [System.Management.Automation.Language.Parser]::ParseFile($devPs1Path, [ref]$tokens, [ref]$parseErrors)
    if ($parseErrors.Count -gt 0) {
        throw "dev.ps1 failed to parse: $($parseErrors -join '; ')"
    }
    $functionAst = $ast.Find(
        { param($node) $node -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq $FunctionName },
        $true
    )
    if (-not $functionAst) {
        throw "Function '$FunctionName' not found in dev.ps1."
    }
    return $functionAst.Extent.Text
}

# --- 1. Structural coverage: Invoke-Setup installs every tool the lint steps require --------

$setupBody = Get-FunctionBodyText -FunctionName "Invoke-Setup"

Assert-True ($setupBody -match "Install-Module PSScriptAnalyzer") `
    "Invoke-Setup installs PSScriptAnalyzer (blocking on the dev.ps1/.githooks priority surface)"
Assert-True ($setupBody -match "Install-ShellCheck") `
    "Invoke-Setup installs shellcheck (blocking, no advisory split)"
Assert-True ($setupBody -match "Install-Shfmt") `
    "Invoke-Setup installs shfmt (blocking, no advisory split)"
Assert-True ($setupBody -match "yamllint") `
    "Invoke-Setup installs yamllint (blocking, no advisory split)"
Assert-True ($setupBody -match "\buv\b.*ruff|ruff.*\buv\b") `
    "Invoke-Setup's ruff step falls back to uv when pipx cannot install it"

# Every one of the five install steps above must fail loud (throw) rather than warn-and-return —
# that silent-success shape is exactly what let #5087 through for yamllint/ruff.
Assert-True (([regex]::Matches($setupBody, "throw ").Count) -ge 5) `
    "Invoke-Setup's tool-install steps throw on failure instead of only warning"

# --- 2. Resolve-FlowOSTool checks .flowos-tooling/bin BEFORE falling back to PATH -----------

$resolveFnBody = Get-FunctionBodyText -FunctionName "Resolve-FlowOSTool"

$repoLocalCheckIndex = $resolveFnBody.IndexOf(".flowos-tooling/bin")
$getCommandIndex = $resolveFnBody.IndexOf("Get-Command")
Assert-True ($repoLocalCheckIndex -ge 0 -and $getCommandIndex -ge 0 -and $repoLocalCheckIndex -lt $getCommandIndex) `
    "Resolve-FlowOSTool checks .flowos-tooling/bin before falling back to Get-Command/PATH"

Assert-True ($resolveFnBody -match "if \(Test-Path -LiteralPath \`$repoLocal\) \{ return \`$repoLocal \}") `
    "Resolve-FlowOSTool returns the repo-local path directly when found, without also consulting PATH"

if ($failures -gt 0) {
    Write-Host "`n$failures assertion(s) FAILED." -ForegroundColor Red
    exit 1
}
Write-Host "`nAll assertions passed." -ForegroundColor Green
