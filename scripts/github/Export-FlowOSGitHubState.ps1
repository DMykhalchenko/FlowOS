#Requires -Version 7.0
<#
.SYNOPSIS
    Thin launcher: exports GitHub state via flowos-github state export.
.DESCRIPTION
    Defaults are supplied by scripts/github/flowos-github.config.json.
    All arguments are passed through to the CLI. Does not mutate GitHub.
.PARAMETER Token
    GitHub token. Falls back to GITHUB_TOKEN / GH_TOKEN env vars.
#>
param([string]$Token = '')

$toolArgs = @('flowos-github', 'state', 'export')
if ($Token) { $toolArgs += '--token', $Token }

& dotnet run --project "$PSScriptRoot\..\..\tools\FlowOS.Tools.GitHub" -- @toolArgs
exit $LASTEXITCODE
