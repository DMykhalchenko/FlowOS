#Requires -Version 7
# PreToolUse(PowerShell) hook — refuse a direct push to a protected branch.
# Thin wrapper: the logic lives in block-push-main.py (single source of truth).
# Forwards stdin to it. Fail-open if python3 is unavailable — a guard must never
# wedge legitimate work.
#
# FlowOS#3040: this file used to carry its own copy of the rules, and the two copies
# missed the same two things — `git push -u origin HEAD`, and resolving the branch
# from the session's project rather than the repo being pushed. Mirrored logic in two
# languages cannot be kept honest by intention; it needs one core and a test.

$payload = [Console]::In.ReadToEnd()
$python  = Get-Command python3 -ErrorAction SilentlyContinue
if (-not $python) { exit 0 }

$payload | & $python.Source (Join-Path $PSScriptRoot 'block-push-main.py')
exit $LASTEXITCODE
