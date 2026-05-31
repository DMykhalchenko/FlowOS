#Requires -Version 7
<#
.SYNOPSIS
    Generic launcher — calls flowos-github CLI with all forwarded arguments.
.EXAMPLE
    .\scripts\github\flowos-github.ps1 backlog normalize
    .\scripts\github\flowos-github.ps1 relation repair
    .\scripts\github\flowos-github.ps1 auth check --capabilities
.NOTES
    This launcher contains no business logic.
    All behavior lives in tools/FlowOS.Tools.GitHub.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$project  = Join-Path $repoRoot 'tools' 'FlowOS.Tools.GitHub'

& dotnet run --project $project -- flowos-github @args
exit $LASTEXITCODE
