#Requires -Version 7
# PreToolUse(Edit|Write|NotebookEdit) hook — refuse to edit a repo file on a protected branch.
# Thin wrapper: the logic lives in block-edit-on-main.py (single source of truth).
# Forwards stdin to it. Fail-open if python3 is unavailable — a guard must never wedge
# legitimate work. Escape hatch: FLOWOS_ALLOW_MAIN_EDIT=1 (honoured by the core).
#
# FlowOS#3043: this file used to carry its own copy of the rules, and both copies resolved the
# repository from $env:CLAUDE_PROJECT_DIR and skipped every file outside it. Mirrored logic in
# two languages cannot be kept honest by intention; it needs one core and a test.

$payload = [Console]::In.ReadToEnd()
$python  = Get-Command python3 -ErrorAction SilentlyContinue
if (-not $python) { exit 0 }

$payload | & $python.Source (Join-Path $PSScriptRoot 'block-edit-on-main.py')
exit $LASTEXITCODE
