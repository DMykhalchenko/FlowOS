#Requires -Version 7.0
<#
.SYNOPSIS
    Thin launcher: detects backlog drift via flowos-github drift detect.
.DESCRIPTION
    Defaults are supplied by scripts/github/flowos-github.config.json.
    All arguments are passed through to the CLI. Does not mutate GitHub.
    Exit code 2 means drift errors were found. Exit code 1 means tool failure.
.PARAMETER Token
    GitHub token. Falls back to GITHUB_TOKEN / GH_TOKEN env vars.
#>
param([string]$Token = '')

$toolArgs = @('flowos-github', 'drift', 'detect')
if ($Token) { $toolArgs += '--token', $Token }

& dotnet run --project "$PSScriptRoot\..\..\tools\FlowOS.Tools.GitHub" -- @toolArgs
exit $LASTEXITCODE
