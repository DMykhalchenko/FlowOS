#Requires -Version 7
# PreToolUse(PowerShell) hook — flowos-first process guard.
# Thin wrapper: the logic lives in flowos-first-guard.py (single source of truth,
# shlex-based parsing). Forwards stdin to it. Fail-open if python3 is unavailable —
# a guard must never wedge legitimate work.

$payload = [Console]::In.ReadToEnd()
$python  = Get-Command python3 -ErrorAction SilentlyContinue
if (-not $python) { exit 0 }

$payload | & $python.Source (Join-Path $PSScriptRoot 'flowos-first-guard.py')
exit $LASTEXITCODE
