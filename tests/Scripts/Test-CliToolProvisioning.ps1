#Requires -Version 7.0
<#
.SYNOPSIS
    Validates flowos CLI provisioning used by ./dev.ps1 tools and activate.ps1 (FlowOS#5088).
.DESCRIPTION
    Dot-sources the REAL scripts/tooling/flowos-cli-tool.ps1 and flowos-local-env.ps1 and drives
    them with an injected runner, so the two defects that made `./dev.ps1 tools` unable to succeed
    on any host are caught here rather than by an operator whose CLI silently stayed old:

      1. the packed CLI always carries a prerelease suffix, so a `dotnet tool` command without
         --prerelease reports "not found in NuGet feeds" for a package sitting in that feed;
      2. dev.ps1 redirects DOTNET_CLI_HOME into the repo, so an unguarded `--global` command reads
         and writes a tool store that is not the one on PATH — and reports success.

    No `dotnet` process is started and no tool is installed: the runner is a stub that records the
    argv and the DOTNET_CLI_HOME in force when it was called.

    Run with: pwsh tests/Scripts/Test-CliToolProvisioning.ps1
#>

$ErrorActionPreference = "Stop"
$failures = 0

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "../..")).Path
. (Join-Path $repoRoot "scripts/tooling/flowos-cli-tool.ps1")
. (Join-Path $repoRoot "scripts/tooling/flowos-local-env.ps1")

function Assert-Equal {
    param($Expected, $Actual, $Label)
    if ($Expected -ne $Actual) {
        Write-Host "FAIL: $Label — expected '$Expected', got '$Actual'" -ForegroundColor Red
        $script:failures++
    }
    else {
        Write-Host "PASS: $Label" -ForegroundColor Green
    }
}

function Assert-True {
    param($Condition, $Label)
    Assert-Equal $true ([bool]$Condition) $Label
}

# --- 1. The command line -------------------------------------------------------------------

foreach ($operation in @("install", "update")) {
    $argv = Get-FlowOSCliToolCommand -Operation $operation -PackageId "FlowOS.Ops.CLI" -Source ".tools/nuget"
    Assert-True ($argv -contains "--prerelease") "$operation carries --prerelease (every packed build is a prerelease)"
    Assert-True ($argv -contains "--global")     "$operation targets the global tool store"
    Assert-Equal "tool"       $argv[0] "$operation is a dotnet tool command"
    Assert-Equal $operation   $argv[1] "$operation names its own operation"
    Assert-True ($argv -contains ".tools/nuget") "$operation searches the requested source"
    # A user-level NuGet.Config with a packageSourceMapping makes dotnet refuse --add-source outright
    # (flowos-ops#3032); --source installs from the one given source.
    Assert-True ($argv -contains "--source")             "$operation names its source with --source"
    Assert-True (-not ($argv -contains "--add-source"))  "$operation does not use --add-source (refused under package source mapping)"
}

# --- 2. The tool store ---------------------------------------------------------------------

$repoLocalHome = Join-Path $repoRoot ".flowos-tooling/dotnet-cli-home"
$userHome = "/tmp/flowos-test-user-home"

$script:observedHome = $null
$script:observedArgs = $null
$recordingRunner = {
    param($ToolArguments)
    $script:observedArgs = $ToolArguments
    $script:observedHome = if (Test-Path -LiteralPath "Env:\DOTNET_CLI_HOME") { $env:DOTNET_CLI_HOME } else { $null }
    return @()
}

# The dev.ps1 situation: DOTNET_CLI_HOME already redirected into the repo when the command runs.
$env:DOTNET_CLI_HOME = $repoLocalHome
$null = Invoke-FlowOSGlobalTool -Arguments @("tool", "list", "--global") -UserCliHome $userHome -Runner $recordingRunner
Assert-Equal $userHome      $script:observedHome    "the tool command runs against the user's store, not the repo-local one"
Assert-Equal $repoLocalHome $env:DOTNET_CLI_HOME    "the repo-local redirect is restored afterwards"

# A caller that had no DOTNET_CLI_HOME at all must not be left with one (activate.ps1's shell).
Remove-Item -LiteralPath "Env:\DOTNET_CLI_HOME" -ErrorAction SilentlyContinue
$null = Invoke-FlowOSGlobalTool -Arguments @("tool", "list", "--global") -UserCliHome $userHome -Runner $recordingRunner
Assert-Equal $userHome $script:observedHome "an unset DOTNET_CLI_HOME is still pointed at the user's store"
Assert-True (-not (Test-Path -LiteralPath "Env:\DOTNET_CLI_HOME")) "an unset DOTNET_CLI_HOME is left unset afterwards"

# No UserCliHome to honour: fall back to the caller's own value rather than inventing a store.
$env:DOTNET_CLI_HOME = $repoLocalHome
$null = Invoke-FlowOSGlobalTool -Arguments @("tool", "list", "--global") -UserCliHome "" -Runner $recordingRunner
Assert-Equal $repoLocalHome $script:observedHome "with no user store recorded, the caller's own value is used unchanged"

Assert-Equal (Join-Path (Join-Path $userHome ".dotnet") "tools") (Get-FlowOSGlobalToolPath -UserCliHome $userHome) `
    "the reported tool store is the --global one under the user's CLI home"

# The store WRITTEN TO and the path REPORTED must be one answer. They were two in the first version of
# this fix: an operator with their own DOTNET_CLI_HOME had the tool installed there while
# activate.ps1 put ~/.dotnet/tools on PATH and printed "ready" — the same store/PATH split #5088 is
# about, produced by the fix for it.
Remove-Item -LiteralPath "Env:\FLOWOS_USER_CLI_HOME" -ErrorAction SilentlyContinue
$customHome = "/tmp/flowos-test-custom-home"
$env:DOTNET_CLI_HOME = $customHome
$null = Invoke-FlowOSGlobalTool -Arguments @("tool", "install", "--global", "x") -UserCliHome "" -Runner $recordingRunner
Assert-Equal $customHome $script:observedHome "an ambient custom DOTNET_CLI_HOME is the store written to"
Assert-Equal (Join-Path (Join-Path $customHome ".dotnet") "tools") (Get-FlowOSGlobalToolPath -UserCliHome "") `
    "and the same one is reported — the writer and the reporter share a resolver"

# --- 2b. The working directory (flowos-ops#3032) -------------------------------------------
# The CLI targets .NET 11 and this repo's global.json pins SDK 10: from the repo root the SDK cannot
# build it (NETSDK1045) nor read a net11 tool package. The install runs from the flowos-ops checkout,
# or from the temp directory when there is none, and the caller's location is put back on every path.

$script:observedLocation = $null
$locationRunner = {
    param($ToolArguments)
    $script:observedLocation = (Get-Location).Path
    return @()
}
$callerLocation = (Get-Location).Path
$elsewhere = [System.IO.Path]::GetTempPath().TrimEnd([System.IO.Path]::DirectorySeparatorChar)

Assert-Equal $elsewhere (Get-FlowOSCliToolWorkingDirectory -OpsPath $elsewhere) "a flowos-ops checkout is the working directory when there is one"
Assert-Equal ([System.IO.Path]::GetTempPath()) (Get-FlowOSCliToolWorkingDirectory) "with no checkout the neutral temp directory is used (no global.json there)"

Set-Location -LiteralPath $repoRoot
$null = Invoke-FlowOSGlobalTool -Arguments @("tool", "list", "--global") -UserCliHome $userHome -Runner $locationRunner -WorkingDirectory $elsewhere
Assert-Equal (Resolve-Path $elsewhere).Path $script:observedLocation "the tool command runs in the requested directory, not in the repo that pins SDK 10"
Assert-Equal (Resolve-Path $repoRoot).Path (Get-Location).Path "the caller's directory is restored afterwards"

$null = Invoke-FlowOSGlobalTool -Arguments @("tool", "list", "--global") -UserCliHome $userHome -Runner $locationRunner
Assert-Equal (Resolve-Path $repoRoot).Path $script:observedLocation "without a working directory the command runs where the caller is (unchanged)"

$throwingRunner = { param($ToolArguments) throw "boom" }
$thrown = $false
try { $null = Invoke-FlowOSGlobalTool -Arguments @("tool", "list", "--global") -UserCliHome $userHome -Runner $throwingRunner -WorkingDirectory $elsewhere } catch { $thrown = $true }
Assert-Equal $true $thrown "the command really threw, so the restore below is checked on the throwing path"
Assert-Equal (Resolve-Path $repoRoot).Path (Get-Location).Path "the caller's directory is restored when the command throws"
Set-Location -LiteralPath $callerLocation

# --- 3. The presence check reads the same store -------------------------------------------

$env:DOTNET_CLI_HOME = $repoLocalHome
$emptyStoreRunner = { param($ToolArguments) return @("Package Id      Version      Commands", "-------------------------------", "reportgenerator 5.4.1       reportgenerator") }
Assert-Equal $false (Test-FlowOSCliToolInstalled -PackageId "FlowOS.Ops.CLI" -UserCliHome $userHome -Runner $emptyStoreRunner) `
    "a store without the CLI reports it absent"

$populatedRunner = { param($ToolArguments) return @("Package Id      Version        Commands", "-------------------------------", "flowos.ops.cli  0.3.74-1012    flowos") }
Assert-Equal $true (Test-FlowOSCliToolInstalled -PackageId "FlowOS.Ops.CLI" -UserCliHome $userHome -Runner $populatedRunner) `
    "a store holding the CLI reports it present, despite dotnet lowercasing the package id"

# --- 4. The environment records the store the redirect displaces ---------------------------

Remove-Item -LiteralPath "Env:\FLOWOS_USER_CLI_HOME" -ErrorAction SilentlyContinue
$env:DOTNET_CLI_HOME = $userHome
$first = Initialize-FlowOSLocalToolingEnvironment -RepositoryRoot $repoRoot
Assert-Equal $userHome $first.UserCliHome "the pre-existing DOTNET_CLI_HOME is recorded as the user's store"
Assert-Equal $first.DotnetCliHome $env:DOTNET_CLI_HOME "DOTNET_CLI_HOME is still redirected into the repo"

# Idempotence is the trap: a second call sees its own redirect in DOTNET_CLI_HOME, and must not
# adopt it as the user's store — that would put the install back where the bug had it.
$second = Initialize-FlowOSLocalToolingEnvironment -RepositoryRoot $repoRoot
Assert-Equal $userHome $second.UserCliHome "a second call keeps the original user store"
Assert-Equal $userHome $env:FLOWOS_USER_CLI_HOME "the user store is exported for the CLI helper to read"

Remove-Item -LiteralPath "Env:\FLOWOS_USER_CLI_HOME" -ErrorAction SilentlyContinue
Remove-Item -LiteralPath "Env:\DOTNET_CLI_HOME" -ErrorAction SilentlyContinue
$unset = Initialize-FlowOSLocalToolingEnvironment -RepositoryRoot $repoRoot
Assert-Equal ([System.Environment]::GetFolderPath("UserProfile")) $unset.UserCliHome `
    "with nothing set, the user's profile is the store dotnet would have used"

# A SIBLING checkout's redirect is not a user store either. Inheriting one from a shell that ran an
# older dev.ps1 elsewhere would install into another working tree, off every PATH — the bug itself,
# reached through the fix.
Remove-Item -LiteralPath "Env:\FLOWOS_USER_CLI_HOME" -ErrorAction SilentlyContinue
$env:DOTNET_CLI_HOME = "/home/someone/other-clone/.flowos-tooling/dotnet-cli-home"
$sibling = Initialize-FlowOSLocalToolingEnvironment -RepositoryRoot $repoRoot
Assert-Equal ([System.Environment]::GetFolderPath("UserProfile")) $sibling.UserCliHome `
    "a sibling checkout's repo-local store is rejected, not adopted as the user's"

# Windows separators reach the same conclusion — the check normalises before comparing.
Remove-Item -LiteralPath "Env:\FLOWOS_USER_CLI_HOME" -ErrorAction SilentlyContinue
$env:DOTNET_CLI_HOME = "C:\src\other-clone\.flowos-tooling\dotnet-cli-home"
$siblingWin = Initialize-FlowOSLocalToolingEnvironment -RepositoryRoot $repoRoot
Assert-Equal ([System.Environment]::GetFolderPath("UserProfile")) $siblingWin.UserCliHome `
    "a backslash-separated repo-local store is rejected too"

Remove-Item -LiteralPath "Env:\FLOWOS_USER_CLI_HOME" -ErrorAction SilentlyContinue
Remove-Item -LiteralPath "Env:\DOTNET_CLI_HOME" -ErrorAction SilentlyContinue

Write-Host ""
if ($failures -gt 0) {
    Write-Host "$failures assertion(s) failed." -ForegroundColor Red
    exit 1
}
Write-Host "All CLI provisioning assertions passed." -ForegroundColor Green
