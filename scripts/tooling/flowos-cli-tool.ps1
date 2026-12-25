#Requires -Version 7.0
<#
.SYNOPSIS
    Provisioning of global .NET tools this repo installs — the flowos CLI, and reportgenerator
    (FlowOS#5088).
.DESCRIPTION
    Dot-source this file. It owns two decisions that `./dev.ps1` and `scripts/tooling/activate.ps1`
    each used to make inline, and each got wrong in the same way: what the `dotnet tool` command line
    must contain, and which tool store it must act on.

    Sets no session preferences on purpose: activate.ps1 is dot-sourced into a live shell, so a
    Set-StrictMode here would land in the operator's own session.
#>

# The tool store `--global` should act on: the one whose bin directory is on PATH. Every function
# below resolves it through here, so the store a command WRITES to and the path the caller REPORTS
# cannot disagree — they did in the first version of this fix, which is how an operator with a custom
# DOTNET_CLI_HOME would have been told "ready" about a directory the install never touched.
function Get-FlowOSUserCliHome {
    [CmdletBinding()]
    [OutputType([string])]
    param([string]$UserCliHome = $env:FLOWOS_USER_CLI_HOME)

    if ($UserCliHome) { return $UserCliHome }
    if ($env:DOTNET_CLI_HOME) { return $env:DOTNET_CLI_HOME }
    return [System.Environment]::GetFolderPath("UserProfile")
}

function Get-FlowOSCliToolCommand {
    [CmdletBinding()]
    [OutputType([string[]])]
    param(
        [Parameter(Mandatory = $true)]
        [ValidateSet("install", "update")]
        [string]$Operation,

        [Parameter(Mandatory = $true)]
        [string]$PackageId,

        [Parameter(Mandatory = $true)]
        [string]$Source
    )

    # --prerelease is load-bearing, not a nicety: every build of FlowOS.Ops.CLI carries a prerelease
    # suffix (0.3.74-1012+<sha>), and `dotnet tool install/update` silently skips prerelease versions
    # without it — then reports "not found in NuGet feeds", naming the feed the package is sitting in.
    # Since the suffix is always present, dropping the flag makes this path fail on every host, with
    # a message that points at the wrong cause (FlowOS#5088).
    #
    # --source, not --add-source: a user-level NuGet.Config with a packageSourceMapping makes dotnet refuse
    # `--add-source` outright («cannot be combined with package source mapping», measured on this host
    # 2026-11-21, flowos-ops#3032). The packed CLI carries its dependencies inside the package, so the one
    # source is enough (the install from a local directory succeeded with it).
    return [string[]]@("tool", $Operation, "--global", $PackageId, "--source", $Source, "--prerelease")
}

# The directory a `dotnet` command that builds or installs the flowos CLI must run in. This repo's global.json
# pins one exact SDK patch (rollForward disabled), so from the repo root the command runs on that SDK, not on
# what the CLI needs: with a net10 pin it refused to build the .NET 11 CLI (NETSDK1045) and could not read its
# tool package («DotnetToolSettings.xml was not found in the package») — both measured on 2026-11-21 against the
# same package, which installed cleanly from the flowos-ops checkout where no global.json pins an SDK
# (flowos-ops#3032, #2922). With no local checkout (the feed path) the temp directory is the neutral place.
function Get-FlowOSCliToolWorkingDirectory {
    [CmdletBinding()]
    [OutputType([string])]
    param([string]$OpsPath)

    if ($OpsPath) { return $OpsPath }
    return [System.IO.Path]::GetTempPath()
}

function Invoke-FlowOSGlobalTool {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [string[]]$Arguments,

        [string]$UserCliHome = $env:FLOWOS_USER_CLI_HOME,

        [scriptblock]$Runner = { param($ToolArguments) & dotnet @ToolArguments },

        # Run the command from this directory and put the caller back afterwards (activate.ps1 is
        # dot-sourced into a live shell, so the location must be restored on every path out).
        [string]$WorkingDirectory
    )

    # `dotnet tool --global` resolves the tool store from DOTNET_CLI_HOME, which dev.ps1's
    # Initialize-Environment redirects into the repo-local .flowos-tooling. Running these commands
    # under that redirect reads an empty store (so the install/update choice is always wrong) and
    # writes the tool into a directory nothing puts on PATH, while the one the shell actually runs
    # stays at its old version — and the step reports success (FlowOS#5088).
    $hadPrevious = Test-Path -LiteralPath "Env:\DOTNET_CLI_HOME"
    $previous = if ($hadPrevious) { $env:DOTNET_CLI_HOME } else { $null }

    $env:DOTNET_CLI_HOME = Get-FlowOSUserCliHome -UserCliHome $UserCliHome

    $moved = $false
    try {
        if ($WorkingDirectory) { Push-Location -LiteralPath $WorkingDirectory; $moved = $true }
        return & $Runner $Arguments
    }
    finally {
        if ($moved) { Pop-Location }
        if ($hadPrevious) { $env:DOTNET_CLI_HOME = $previous }
        elseif (Test-Path -LiteralPath "Env:\DOTNET_CLI_HOME") { Remove-Item -LiteralPath "Env:\DOTNET_CLI_HOME" }
    }
}

function Test-FlowOSCliToolInstalled {
    [CmdletBinding()]
    [OutputType([bool])]
    param(
        [string]$PackageId = "FlowOS.Ops.CLI",

        [string]$UserCliHome = $env:FLOWOS_USER_CLI_HOME,

        [scriptblock]$Runner = { param($ToolArguments) & dotnet @ToolArguments 2>$null }
    )

    $listed = Invoke-FlowOSGlobalTool -Arguments @("tool", "list", "--global") -UserCliHome $UserCliHome -Runner $Runner
    return [bool]($listed | Where-Object { $_ -imatch [regex]::Escape($PackageId) })
}

# Where `--global` actually lands, so a green run says which store it wrote to rather than leaving
# the reader to assume the one on PATH.
function Get-FlowOSGlobalToolPath {
    [CmdletBinding()]
    [OutputType([string])]
    param([string]$UserCliHome = $env:FLOWOS_USER_CLI_HOME)

    return (Join-Path (Join-Path (Get-FlowOSUserCliHome -UserCliHome $UserCliHome) ".dotnet") "tools")
}
