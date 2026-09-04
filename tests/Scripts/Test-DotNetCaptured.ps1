#Requires -Version 7.0
<#
.SYNOPSIS
    Validates Invoke-DotNetCaptured's return shape used by dev.ps1 (#5086).
.DESCRIPTION
    Dot-sources the REAL scripts/tooling/dotnet-capture.ps1, so a regression to the pipeline
    plumbing is caught here rather than by a 282-line `ci` log whose Test/Build/Restore steps are
    all silently empty despite exiting 0. A copy of the logic would prove nothing.

    The bug (#5086): the `Tee-Object` statement inside the function had no explicit sink. As a
    bare, unreceived statement, PowerShell folded its piped-through output into the function's own
    return value — so every caller's `$result = Invoke-DotNetCaptured ...` received a stray
    System.Object[] (each captured line, plus the trailing pscustomobject) instead of the single
    object the function declares, and `$result.ExitCode` only kept working by accident, via member
    enumeration picking it off the one array element that had it.

    Runs the REAL `dotnet` binary (`dotnet --version`) rather than a stub — the bug was in how the
    pipeline output escaped the function, not in anything `dotnet` itself returns, so a fake
    command would not have caught it.

    Run with: pwsh tests/Scripts/Test-DotNetCaptured.ps1
#>

$ErrorActionPreference = "Stop"
$failures = 0

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "../..")).Path
. (Join-Path $repoRoot "scripts/tooling/dotnet-capture.ps1")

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

$result = Invoke-DotNetCaptured -Arguments @("--version")

# The signature of #5086: a corrupted return is a System.Object[], not the declared single object.
Assert-True ($result -is [System.Management.Automation.PSCustomObject]) `
    "Invoke-DotNetCaptured returns a single PSCustomObject, not an array"

Assert-True ($result.ExitCode -eq 0) "ExitCode is 0 for a successful dotnet invocation"
Assert-True ($result.Output -match '\d+\.\d+\.\d+') "Output captured the dotnet --version text"

if ($failures -gt 0) {
    Write-Host "$failures assertion(s) failed." -ForegroundColor Red
    exit 1
}

Write-Host "All Invoke-DotNetCaptured assertions passed." -ForegroundColor Green
