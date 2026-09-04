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

# Only target known-verbose build/test commands, decided POSITIONALLY.
#
# This used to be a `-like "*$target*"` scan over the whole command string, so a command whose quoted
# ARGUMENT text merely mentioned a build — `git commit -m "... dev.ps1 ci ..."` — was rewritten too
# (flowos-ops#1594). Commit-message and chat prose is data, not the command, and it can only ever land
# at argv[2] or later of its own invocation. Reading argv[0]/argv[1] puts it out of reach.
# PSParser classifies `900` in `timeout 900 dotnet build` as `Number`, so a filter that keeps only
# Command/CommandArgument DROPS it and every positional count after it is off by one. Keep every token
# that can be an argv word; drop only the punctuation.
$tokens = try { [System.Management.Automation.PSParser]::Tokenize($cmd, [ref]$null) } catch { @() }
$argv = @($tokens |
    Where-Object { $_.Type -in @('Command', 'CommandArgument', 'CommandParameter', 'Number', 'String', 'Variable') } |
    ForEach-Object { [string]$_.Content })

# Strip wrappers that precede the real command, with their own flags and duration arguments — the
# index walks forward rather than reslicing the array, because `$a[1..($a.Count-1)]` on a
# single-element array is `$a[1..0]`, an INCLUSIVE REVERSE range that yields the same array back and
# spins this loop forever. A PreToolUse hook that never returns wedges the tool call.
$wrappers = @('timeout', 'env', 'nice', 'command', 'exec', 'stdbuf')
$i = 0
$inWrapper = $false
while ($i -lt $argv.Count) {
    $t = $argv[$i]
    if ($t -match '^[A-Za-z_][A-Za-z0-9_]*=') { $i++ }
    elseif ($wrappers -contains $t) { $inWrapper = $true; $i++ }
    elseif ($inWrapper -and ($t.StartsWith('-') -or $t -match '^[0-9]+(\.[0-9]+)?[smhd]?$')) { $i++ }
    else { break }
}
$argv = @(if ($i -lt $argv.Count) { $argv[$i..($argv.Count - 1)] } else { @() })

function Test-VerboseBuild($a) {
    if ($a.Count -lt 2) { return $false }
    $head = Split-Path -Leaf $a[0]
    $verb = $a[1]
    if ($head -eq 'dotnet') { return $verb -in @('build', 'test') }
    if ($head -like '*dev.ps1') { return $verb -in @('fast', 'ci', 'coverage', 'integration') }
    if ($head -in @('pwsh', 'powershell')) {
        $rest = @($a[1..($a.Count - 1)] | Where-Object { -not $_.StartsWith('-') })
        return $rest.Count -ge 2 -and (Split-Path -Leaf $rest[0]) -like '*dev.ps1' -and $rest[1] -in @('fast', 'ci', 'coverage', 'integration')
    }
    return $false
}

if (-not (Test-VerboseBuild $argv)) { '{}'; exit 0 }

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
