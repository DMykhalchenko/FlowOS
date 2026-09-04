#Requires -Version 7.0
<#
.SYNOPSIS
    Runs `dotnet` while still streaming its output live, and returns both the exit code and the
    captured text (#5086).
.DESCRIPTION
    Dot-source this file. `Invoke-DotNetCaptured` pipes `dotnet`'s combined output through
    `Tee-Object` so a long-running step is not silent for minutes, while also collecting the text
    a caller needs for a crash predicate (see runner-crash.ps1).

    The one thing this function must never do again: leave the `Tee-Object` statement without an
    explicit sink. A bare, unreceived statement inside a function is folded into that function's
    own return value — so the piped-through output silently concatenated onto the trailing
    `pscustomobject`, corrupting every caller's `$result` into a stray array instead of the single
    object it declares, and nothing printed to the host either (#5086, found via a 282-line `ci`
    log whose Test/Build/Restore steps were all empty despite exiting 0). `Out-Host` is the
    explicit sink that keeps this from recurring.

    Covered by tests/Scripts/Test-DotNetCaptured.ps1, which dot-sources THIS file and calls the
    real `dotnet` binary — a stubbed command would not have caught #5086, since the bug was in
    how the pipeline output escaped the function, not in anything `dotnet` returned.
#>

function Invoke-DotNetCaptured {
    param(
        [Parameter(Mandatory = $true)]
        [string[]]$Arguments
    )

    $captured = $null
    & dotnet @Arguments 2>&1 | Tee-Object -Variable captured | Out-Host
    $exitCode = $LASTEXITCODE

    return [pscustomobject]@{
        ExitCode = $exitCode
        Output   = ($captured | Out-String)
    }
}
