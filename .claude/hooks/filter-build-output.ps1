#Requires -Version 7
# PreToolUse(PowerShell) hook — mirrors filter-build-output.sh for the PowerShell tool.
# Rewrites known-verbose build/test commands to pipe through a noise filter, dropping
# per-project "Project -> X.dll" success lines while keeping every warning, error, test
# result, and summary.  The original exit code is preserved via $LASTEXITCODE.
# Set FLOWOS_BUILD_FILTER=off to disable.

$ErrorActionPreference = 'Stop'
$payload = [Console]::In.ReadToEnd()
$json    = $payload | ConvertFrom-Json
$cmd     = [string]($json.tool_input.command)

if ($env:FLOWOS_BUILD_FILTER -eq 'off' -or -not $cmd) { '{}'; exit 0 }

# Only target known-verbose build/test commands.
$targets = 'dotnet build', 'dotnet test', 'dev.ps1 fast', 'dev.ps1 ci', 'dev.ps1 coverage', 'dev.ps1 integration'
if (-not ($targets | Where-Object { $cmd -like "*$_*" })) { '{}'; exit 0 }

# Leave commands that already pipe, redirect, or chain alone — rewriting them is unsafe.
if ($cmd -match '[|>]' -or $cmd -match '&&' -or $cmd -match ';') { '{}'; exit 0 }

$noise    = '^\s+\S.*\s+->\s+.*\.(dll|exe)$|^\s+Determining projects to restore|^\s+All projects are up-to-date for restore'
$filtered = "& { $cmd } 2>&1 | ForEach-Object { `$s = `$_.ToString(); if (`$s -notmatch '$noise') { `$s } }; exit `$LASTEXITCODE"

@{
    hookSpecificOutput = @{
        hookEventName      = 'PreToolUse'
        permissionDecision = 'allow'
        updatedInput       = @{ command = $filtered }
    }
} | ConvertTo-Json -Depth 5 -Compress
exit 0
