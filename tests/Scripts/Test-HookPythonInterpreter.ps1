#Requires -Version 7.0
<#
.SYNOPSIS
    Validates the pre-commit hook's python interpreter resolution (flowos-ops#1563).
.DESCRIPTION
    On Windows 11 the App Execution Aliases make `python3` resolve to a Microsoft Store stub that
    prints "Python was not found" and exits 9009. `Get-Command python3` finds it, so the hook's
    `python` fallback was never reached, and every commit on that host was blocked — reported as an
    internal-identifier LEAK FINDING, with no findings printed.

    The function under test is EXTRACTED FROM THE HOOK ITSELF rather than copied here. A copy would
    pass while the shipped hook was broken, which is the failure this suite exists to catch.

    Run with: pwsh tests/Scripts/Test-HookPythonInterpreter.ps1
#>

$ErrorActionPreference = "Stop"
$failures = 0

function Assert-Equal {
    param($Expected, $Actual, $Label)
    if ($Expected -ne $Actual) {
        Write-Host "FAIL: $Label — expected '$Expected', got '$Actual'" -ForegroundColor Red
        $script:failures++
    }
    else { Write-Host "PASS: $Label" -ForegroundColor Green }
}

function Assert-True {
    param([bool]$Condition, $Label)
    Assert-Equal $true $Condition $Label
}

function Invoke-ExtractedHookSource {
    # Deliberate, scoped to this one function: the suite must evaluate the shipped hook's own
    # source (see the file header) so it cannot pass against a hook that no longer contains the
    # function under test — a copy pasted here instead would not catch that.
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSAvoidUsingInvokeExpression', '', Justification = 'Evaluates the real hook source on purpose — see function comment.')]
    param([string]$Source)
    Invoke-Expression $Source
}

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "../..")).Path
$hookPath = Join-Path $repoRoot ".githooks/pre-commit.ps1"
if (-not (Test-Path -LiteralPath $hookPath)) {
    Write-Host "FAIL: the hook under test is not at $hookPath — this suite measured nothing." -ForegroundColor Red
    exit 1
}
$hookSource = Get-Content -LiteralPath $hookPath -Raw

# Lift the function out of the shipped hook, by brace matching from its declaration. A rename or a
# deletion is a FAILURE here rather than a silently skipped test: this suite must not be able to pass
# against a hook that no longer contains the thing it claims to check.
$start = $hookSource.IndexOf("function Resolve-PythonInterpreter")
if ($start -lt 0) {
    Write-Host "FAIL: Resolve-PythonInterpreter is not defined in $hookPath — nothing was tested." -ForegroundColor Red
    exit 1
}
$open = $hookSource.IndexOf("{", $start)
$depth = 0
$end = -1
for ($i = $open; $i -lt $hookSource.Length; $i++) {
    if ($hookSource[$i] -eq "{") { $depth++ }
    elseif ($hookSource[$i] -eq "}") { $depth--; if ($depth -eq 0) { $end = $i; break } }
}
if ($end -lt 0) {
    Write-Host "FAIL: could not find the end of Resolve-PythonInterpreter — nothing was tested." -ForegroundColor Red
    exit 1
}
# Dot-sourced so the function Invoke-Expression defines lands in THIS scope, not a private one that
# vanishes when Invoke-ExtractedHookSource returns.
. Invoke-ExtractedHookSource $hookSource.Substring($start, $end - $start + 1)

# A stub that behaves like the Store alias: answers to its name, exits non-zero, interprets nothing.
# (The POSIX shell truncates 9009 to 49 on the way out; what matters, and what the hook reads, is that
# it is not zero.)
$sandbox = Join-Path ([IO.Path]::GetTempPath()) ("flowos-py-" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $sandbox -Force | Out-Null
$originalPath = $env:PATH
$realPython = (Get-Command "python3" -ErrorAction SilentlyContinue)?.Source

try {
    if (-not $realPython) {
        Write-Host "SKIP: no python3 on this host to act as the working candidate." -ForegroundColor Yellow
        exit 0
    }

    # $IsWindows is a PowerShell automatic variable — read, never assigned.
    $stubPath = Join-Path $sandbox ($IsWindows ? "python3.cmd" : "python3")
    $workingPath = Join-Path $sandbox ($IsWindows ? "python.cmd" : "python")
    if ($IsWindows) {
        Set-Content -LiteralPath $stubPath -Value "@echo Python was not found; run without arguments to install from the Microsoft Store...`r`n@exit /b 9009"
        Set-Content -LiteralPath $workingPath -Value "@`"$realPython`" %*"
    }
    else {
        Set-Content -LiteralPath $stubPath -Value "#!/bin/sh`necho 'Python was not found; run without arguments to install from the Microsoft Store...'`nexit 9009"
        Set-Content -LiteralPath $workingPath -Value "#!/bin/sh`nexec '$realPython' `"`$@`""
        chmod +x $stubPath $workingPath
    }

    # THE regression. Both are on PATH, the stub answers to the preferred name — the shipped logic
    # (`Get-Command python3`) picks it and never reaches the fallback.
    $env:PATH = $sandbox + [IO.Path]::PathSeparator + $originalPath
    Assert-Equal $stubPath (Get-Command "python3").Source "control: the stub IS what the name resolves to"

    $resolved = Resolve-PythonInterpreter
    Assert-True ($null -ne $resolved) "an interpreter is found despite the stub"
    Assert-Equal $workingPath $resolved.Source "the working interpreter is chosen, not the stub"

    # The control that makes the assertion above mean something: with NO working candidate, the answer
    # is null — not the stub. A resolver that returned the first name it saw would pass the test above
    # on a host where the fallback happens to come first.
    Remove-Item -LiteralPath $workingPath -Force
    Assert-Equal $null (Resolve-PythonInterpreter) "a host with only a broken candidate resolves to nothing"

    # And with nothing shadowing it, the ordinary host is unaffected.
    $env:PATH = $originalPath
    Assert-True ($null -ne (Resolve-PythonInterpreter)) "an ordinary host still resolves its python"
}
finally {
    $env:PATH = $originalPath
    Remove-Item -LiteralPath $sandbox -Recurse -Force -ErrorAction SilentlyContinue
}

# The second half of #1563: the hook must not call a scan that could not run a "finding". Exit 2 is
# flowos-edit-guard.py's own "found something"; anything else means nothing was scanned, and the
# sentence the author reads has to say which of the two happened.
Assert-True ($hookSource -match '\$guardExit -ne 0 -and \$guardExit -ne 2') "a non-2 exit is handled separately from findings"
Assert-True ($hookSource -match 'DID NOT RUN') "and its message says the scan did not run"
Assert-True ($hookSource -match '\$guardExit -eq 2') "findings are keyed on the guard's own exit 2"

if ($failures -gt 0) {
    Write-Host "`n$failures test(s) failed." -ForegroundColor Red
    exit 1
}
Write-Host "`nAll tests passed." -ForegroundColor Green
exit 0
