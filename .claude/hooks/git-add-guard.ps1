#Requires -Version 7
# PreToolUse(PowerShell) hook — git-add-guard (#2318).
# Thin wrapper: the logic lives in git-add-guard.py (single source of truth,
# shlex-based parsing). Forwards stdin to it. Fail-open if python3 is unavailable —
# a guard must never wedge legitimate work.

$payload = [Console]::In.ReadToEnd()
$python  = Get-Command python3 -ErrorAction SilentlyContinue
if (-not $python) { exit 0 }

$payload | & $python.Source (Join-Path $PSScriptRoot 'git-add-guard.py')
exit $LASTEXITCODE
