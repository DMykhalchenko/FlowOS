Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Initialize-FlowOSLocalToolingEnvironment {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [string]$RepositoryRoot
    )

    $toolingRoot = Join-Path $RepositoryRoot ".flowos-tooling"
    $dotnetCliHome = Join-Path $toolingRoot "dotnet-cli-home"
    $nugetPackages = Join-Path $toolingRoot "nuget\packages"
    $nugetHttpCache = Join-Path $toolingRoot "nuget\http-cache"
    $nugetScratch = Join-Path $toolingRoot "nuget\scratch"
    $tempRoot = Join-Path $toolingRoot "tmp"
    $appDataRoot = Join-Path $toolingRoot "appdata"
    $localAppDataRoot = Join-Path $toolingRoot "localappdata"

    $paths = @(
        $toolingRoot,
        $dotnetCliHome,
        $nugetPackages,
        $nugetHttpCache,
        $nugetScratch,
        $tempRoot,
        $appDataRoot,
        $localAppDataRoot
    )

    foreach ($path in $paths) {
        if (-not (Test-Path -LiteralPath $path)) {
            New-Item -ItemType Directory -Path $path -Force | Out-Null
        }
    }

    # DOTNET_CLI_HOME is also where `dotnet tool --global` keeps its store, so the redirect below
    # moves the global tool store into the repo — a place nothing puts on PATH. Record the store it
    # displaces, so CLI provisioning can keep targeting the one the shell actually runs (FlowOS#5088).
    # Idempotent: a second call in the same session must not collapse this onto the repo-local path.
    # ANY repo-local store is rejected, not just this checkout's: a shell that ran an older dev.ps1 in
    # a sibling clone still exports that clone's redirect, and adopting it would reproduce the exact
    # bug through the fix — installing to a store no PATH points at, in someone else's working tree.
    $inheritedIsRepoLocal =
        $env:DOTNET_CLI_HOME -and
        ($env:DOTNET_CLI_HOME -replace '\\', '/').TrimEnd('/').EndsWith(".flowos-tooling/dotnet-cli-home")

    $userCliHome = if ($env:FLOWOS_USER_CLI_HOME) {
        $env:FLOWOS_USER_CLI_HOME
    }
    elseif ($env:DOTNET_CLI_HOME -and -not $inheritedIsRepoLocal) {
        $env:DOTNET_CLI_HOME
    }
    else {
        [System.Environment]::GetFolderPath("UserProfile")
    }

    $env:FLOWOS_TOOLING_ROOT = $toolingRoot
    $env:FLOWOS_USER_CLI_HOME = $userCliHome
    $env:DOTNET_CLI_HOME = $dotnetCliHome
    $env:NUGET_PACKAGES = $nugetPackages
    $env:NUGET_HTTP_CACHE_PATH = $nugetHttpCache
    $env:NUGET_SCRATCH = $nugetScratch
    $env:TEMP = $tempRoot
    $env:TMP = $tempRoot
    $env:APPDATA = $appDataRoot
    $env:LOCALAPPDATA = $localAppDataRoot
    $env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = "1"
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"

    return [pscustomobject]@{
        RepositoryRoot = $RepositoryRoot
        ToolingRoot = $toolingRoot
        DotnetCliHome = $dotnetCliHome
        UserCliHome = $userCliHome
        NuGetPackages = $nugetPackages
        NuGetHttpCache = $nugetHttpCache
        NuGetScratch = $nugetScratch
        TempRoot = $tempRoot
        AppDataRoot = $appDataRoot
        LocalAppDataRoot = $localAppDataRoot
    }
}
