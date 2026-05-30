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

    $env:FLOWOS_TOOLING_ROOT = $toolingRoot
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
        NuGetPackages = $nugetPackages
        NuGetHttpCache = $nugetHttpCache
        NuGetScratch = $nugetScratch
        TempRoot = $tempRoot
        AppDataRoot = $appDataRoot
        LocalAppDataRoot = $localAppDataRoot
    }
}
