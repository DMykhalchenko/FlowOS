param(
    [Parameter(Position = 0)]
    [ValidateSet("fast", "build", "test", "coverage", "ci", "setup")]
    [string]$Stage = "fast",

    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Debug"
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"

$solutionPath = "FlowOS.sln"
$coverageResultsDir = Join-Path "artifacts" "coverage"
$repoRoot = (Resolve-Path $PSScriptRoot).Path
$toolingEnvScript = Join-Path $repoRoot "scripts\tooling\flowos-local-env.ps1"
$nugetConfigPath = Join-Path $repoRoot ".nuget\NuGet.Config"

function Invoke-Step {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Name,
        [Parameter(Mandatory = $true)]
        [scriptblock]$Action
    )

    Write-Host "==> $Name" -ForegroundColor Cyan
    & $Action
}

function Invoke-DotNet {
    param(
        [Parameter(Mandatory = $true)]
        [string[]]$Arguments
    )

    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet command failed: dotnet $($Arguments -join ' ')"
    }
}

function Ensure-Solution {
    if (-not (Test-Path -LiteralPath $solutionPath)) {
        throw "Solution file '$solutionPath' was not found."
    }
}

function Initialize-Environment {
    if (-not (Test-Path -LiteralPath $toolingEnvScript)) {
        throw "Local tooling environment script not found: $toolingEnvScript"
    }

    . $toolingEnvScript
    $info = Initialize-FlowOSLocalToolingEnvironment -RepositoryRoot $repoRoot
    Write-Host "Tooling environment root: $($info.ToolingRoot)" -ForegroundColor DarkGray

    if (-not (Test-Path -LiteralPath $nugetConfigPath)) {
        throw "Repo-local NuGet config not found: $nugetConfigPath"
    }
}

function Invoke-Restore {
    $maxAttempts = 3
    $attempt = 0

    Invoke-Step -Name "Restore" -Action {
        while ($attempt -lt $maxAttempts) {
            $attempt++
            & dotnet restore $solutionPath --configfile $nugetConfigPath

            if ($LASTEXITCODE -eq 0) {
                return
            }

            if ($attempt -lt $maxAttempts) {
                $delaySeconds = 2 * $attempt
                Write-Host "Restore failed (attempt $attempt/$maxAttempts). Retrying in $delaySeconds seconds..." -ForegroundColor Yellow
                Start-Sleep -Seconds $delaySeconds
            }
        }

        throw "dotnet restore failed after $maxAttempts attempts."
    }
}

function Invoke-Build {
    param(
        [switch]$NoRestore
    )

    $dotnetArgs = @("build", $solutionPath, "-c", $Configuration, "--nologo", "-v", "minimal")
    if ($NoRestore) {
        $dotnetArgs += "--no-restore"
    }

    Invoke-Step -Name "Build ($Configuration)" -Action {
        Invoke-DotNet -Arguments $dotnetArgs
    }
}

function Invoke-Test {
    param(
        [switch]$NoBuild,
        [switch]$CollectCoverage
    )

    $dotnetArgs = @("test", $solutionPath, "-c", $Configuration, "--nologo", "-v", "minimal")
    if ($NoBuild) {
        $dotnetArgs += "--no-build"
    }
    if ($CollectCoverage) {
        if (-not (Test-Path -LiteralPath $coverageResultsDir)) {
            New-Item -ItemType Directory -Path $coverageResultsDir -Force | Out-Null
        }
        $dotnetArgs += @(
            "--collect:XPlat Code Coverage",
            "--logger:trx",
            "--results-directory", $coverageResultsDir
        )
    }

    $stepName = if ($CollectCoverage) { "Test+Coverage ($Configuration)" } else { "Test ($Configuration)" }
    Invoke-Step -Name $stepName -Action {
        Invoke-DotNet -Arguments $dotnetArgs
    }
}

function Invoke-Setup {
    Invoke-Step -Name "Configure hooks path" -Action {
        & git config core.hooksPath .githooks
        if ($LASTEXITCODE -ne 0) {
            throw "Failed to configure git hooks path."
        }

        if (-not (Test-Path -LiteralPath ".githooks")) {
            Write-Host "Note: .githooks directory does not exist yet. It is expected to be added by issue #45." -ForegroundColor Yellow
        }

        Write-Host "Configured git hooks path: .githooks"
    }
}

Ensure-Solution
Initialize-Environment

switch ($Stage) {
    "fast" {
        Invoke-Restore
        Invoke-Build -NoRestore
    }
    "build" {
        Invoke-Restore
        Invoke-Build -NoRestore
    }
    "test" {
        Invoke-Restore
        Invoke-Build -NoRestore
        Invoke-Test -NoBuild
    }
    "ci" {
        Invoke-Restore
        Invoke-Build -NoRestore
        Invoke-Test -NoBuild -CollectCoverage
    }
    "coverage" {
        Invoke-Restore
        Invoke-Build -NoRestore
        Invoke-Test -NoBuild -CollectCoverage
    }
    "setup" {
        Invoke-Setup
    }
    default {
        throw "Unknown stage '$Stage'."
    }
}

Write-Host "Stage '$Stage' completed successfully." -ForegroundColor Green
