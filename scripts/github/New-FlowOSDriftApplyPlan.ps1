#Requires -Version 7.0
<#
.SYNOPSIS
    Thin launcher: generates drift apply plan via flowos-github drift plan.
.DESCRIPTION
    Defaults are supplied by scripts/github/flowos-github.config.json.
    All arguments are passed through to the CLI. Does not mutate GitHub.
#>
& dotnet run --project "$PSScriptRoot\..\..\tools\FlowOS.Tools.GitHub" -- flowos-github drift plan $args
exit $LASTEXITCODE
