# PreToolUse(PowerShell) hook — block backtick/$() inside DOUBLE quotes in the prose-carrying CLI
# commands (`flowos msg send`, `flowos issue create`, `gh issue/pr create`).
# Thin wrapper: the logic lives in msg-send-guard.py (single source of truth). Forwards stdin
# to it. Fail-open if python3 is unavailable (flowos-ops#799, flowos-ops#834).
$ErrorActionPreference = 'SilentlyContinue'
$py = Get-Command python3 -ErrorAction SilentlyContinue
if (-not $py) { $py = Get-Command python -ErrorAction SilentlyContinue }
if (-not $py) { exit 0 }
$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
$input | & $py.Source (Join-Path $dir 'msg-send-guard.py')
exit $LASTEXITCODE
