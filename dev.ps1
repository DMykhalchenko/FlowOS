param(
    [Parameter(Position = 0)]
    [ValidateSet("fast", "build", "test", "coverage", "integration", "ci", "format", "setup", "tools", "local-up", "local-down")]
    [string]$Stage = "fast",

    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Debug"
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"

$solutionPath = "FlowOS.sln"
$coverageResultsDir = Join-Path "artifacts" "coverage"
$coverageReportDir  = Join-Path "artifacts" "coverage-report"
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

function Invoke-Format {
    param(
        [switch]$VerifyOnly
    )

    $dotnetArgs = @("format", $solutionPath, "--verbosity", "minimal")
    if ($VerifyOnly) {
        $dotnetArgs += "--verify-no-changes"
    }

    $stepName = if ($VerifyOnly) { "Format Check (verify-no-changes)" } else { "Format" }
    Invoke-Step -Name $stepName -Action {
        Invoke-DotNet -Arguments $dotnetArgs
    }
}

function Invoke-Test {
    param(
        [switch]$NoBuild,
        [switch]$CollectCoverage
    )

    $dotnetArgs = @("test", $solutionPath, "-c", $Configuration, "--nologo", "-v", "minimal", "--filter", "Category!=RequiresDocker")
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

function Invoke-ContainerTest {
    param(
        [switch]$NoBuild,
        [switch]$CollectCoverage
    )

    Invoke-Step -Name "Container runtime check" -Action {
        $runtime = $null
        foreach ($candidate in @("podman", "docker")) {
            $cmd = Get-Command $candidate -ErrorAction SilentlyContinue
            if ($cmd) { $runtime = $candidate; break }
        }
        if (-not $runtime) {
            throw "No container runtime found. Install Podman or Docker and ensure it is on PATH."
        }
        Write-Host "  Runtime: $runtime" -ForegroundColor DarkGray

        # Verify daemon is reachable
        & $runtime info *>$null
        if ($LASTEXITCODE -ne 0) {
            throw "$runtime daemon is not running. Start it before running container tests."
        }
    }

    $dotnetArgs = @("test", $solutionPath, "-c", $Configuration, "--nologo", "-v", "minimal", "--filter", "Category=RequiresDocker")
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

    $stepName = if ($CollectCoverage) { "Container Tests+Coverage ($Configuration)" } else { "Container Tests ($Configuration)" }
    Invoke-Step -Name $stepName -Action {
        Invoke-DotNet -Arguments $dotnetArgs
    }
}

function Invoke-CoverageReport {
    Invoke-Step -Name "Coverage Report (HTML + summary)" -Action {
        # Require reportgenerator — installed by 'dev.ps1 setup'
        $rg = Get-Command "reportgenerator" -ErrorAction SilentlyContinue
        if (-not $rg) {
            Write-Host "  reportgenerator not found. Run './dev.ps1 setup' to install it." -ForegroundColor Yellow
            Write-Host "  Skipping HTML report generation." -ForegroundColor Yellow
            return
        }

        # Collect all coverage XML files from both unit and container test runs
        $xmlFiles = Get-ChildItem -Path $coverageResultsDir -Filter "coverage.cobertura.xml" -Recurse -ErrorAction SilentlyContinue
        if (-not $xmlFiles) {
            Write-Host "  No coverage XML files found in $coverageResultsDir. Run a test stage first." -ForegroundColor Yellow
            return
        }

        $reports = ($xmlFiles | Select-Object -ExpandProperty FullName) -join ";"

        if (-not (Test-Path -LiteralPath $coverageReportDir)) {
            New-Item -ItemType Directory -Path $coverageReportDir -Force | Out-Null
        }

        & reportgenerator `
            -reports:$reports `
            -targetdir:$coverageReportDir `
            -reporttypes:"Html;MarkdownSummaryGithub;Cobertura" `
            -assemblyfilters:"-*.Tests*;-*.Tests.*" `
            -verbosity:Warning

        if ($LASTEXITCODE -ne 0) {
            throw "reportgenerator failed."
        }

        $summaryPath = Join-Path $coverageReportDir "SummaryGithub.md"
        $htmlPath    = Join-Path $coverageReportDir "index.html"
        Write-Host ""
        Write-Host "  Coverage report written to: $coverageReportDir" -ForegroundColor Green
        if (Test-Path $htmlPath)    { Write-Host "  HTML:    $htmlPath" -ForegroundColor DarkGray }
        if (Test-Path $summaryPath) {
            Write-Host "  Summary: $summaryPath" -ForegroundColor DarkGray
            Write-Host ""
            Get-Content $summaryPath | Select-Object -First 20 | Write-Host
        }
    }
}

function Invoke-Tools {
    $binDir = Join-Path $repoRoot ".flowos-tooling\bin"
    $activateScript = Join-Path $repoRoot "scripts\tooling\activate.ps1"

    Invoke-Step -Name "Publish CLI tools to .flowos-tooling/bin" -Action {
        $tools = @(
            @{ Project = "tools\FlowOS.Tools.GitHub\FlowOS.Tools.GitHub.csproj"; Exe = "flowos-github.exe" },
            @{ Project = "tools\FlowOS.Tools.ContextIndex\FlowOS.Tools.ContextIndex.csproj"; Exe = "flowos-context.exe" }
        )

        foreach ($tool in $tools) {
            $projectPath = Join-Path $repoRoot $tool.Project
            Invoke-DotNet -Arguments @("publish", $projectPath, "-c", "Release", "--output", $binDir, "--nologo", "--configfile", $nugetConfigPath, "-v", "minimal")
            Write-Host "  Published: $($tool.Exe)" -ForegroundColor DarkGray
        }

        Write-Host ""
        Write-Host "Tools published to: $binDir" -ForegroundColor Green
        Write-Host "To use without full path, run:" -ForegroundColor Cyan
        Write-Host "  . ./scripts/tooling/activate.ps1" -ForegroundColor White
    }
}

function Invoke-LocalUp {
    Invoke-Step -Name "Start local stack (Podman Compose)" -Action {
        & podman-compose -f compose.yaml up -d --build
        if ($LASTEXITCODE -ne 0) {
            throw "podman-compose up failed."
        }
        Write-Host "Local stack started. Web: http://localhost:8080" -ForegroundColor Green
        Write-Host "Health: http://localhost:8080/health/ready" -ForegroundColor DarkGray
    }
}

function Invoke-LocalDown {
    Invoke-Step -Name "Stop local stack (Podman Compose)" -Action {
        & podman-compose -f compose.yaml down
        if ($LASTEXITCODE -ne 0) {
            throw "podman-compose down failed."
        }
        Write-Host "Local stack stopped." -ForegroundColor Green
    }
}

function Write-BuildStamp {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Stage
    )

    $stampDir = Join-Path $repoRoot ".tmp\flowos\build-stamp"
    if (-not (Test-Path -LiteralPath $stampDir)) {
        New-Item -ItemType Directory -Path $stampDir -Force | Out-Null
    }

    $hash = switch ($Stage) {
        "fast" {
            # Staged tree hash — matches the exact state the pre-commit hook will see.
            $tree = & git write-tree 2>$null
            if ($LASTEXITCODE -eq 0 -and -not [string]::IsNullOrWhiteSpace($tree)) { $tree.Trim() } else { $null }
        }
        "ci" {
            # HEAD commit hash — matches what the pre-push hook will see.
            $head = & git rev-parse HEAD 2>$null
            if ($LASTEXITCODE -eq 0 -and -not [string]::IsNullOrWhiteSpace($head)) { $head.Trim() } else { $null }
        }
        default { $null }
    }

    if ($null -ne $hash) {
        # Remove stale stamps for this stage before writing the new one.
        Get-ChildItem -Path $stampDir -Filter "$Stage-*.stamp" -ErrorAction SilentlyContinue | Remove-Item -Force
        $stampFile = Join-Path $stampDir "$Stage-$hash.stamp"
        [datetime]::UtcNow.ToString("o") | Set-Content -LiteralPath $stampFile -NoNewline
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

    Invoke-Step -Name "Install reportgenerator (global dotnet tool)" -Action {
        $rg = Get-Command "reportgenerator" -ErrorAction SilentlyContinue
        if ($rg) {
            Write-Host "  reportgenerator already installed at: $($rg.Source)" -ForegroundColor DarkGray
            return
        }

        Write-Host "  Installing dotnet-reportgenerator-globaltool..." -ForegroundColor DarkGray
        & dotnet tool install --global dotnet-reportgenerator-globaltool
        if ($LASTEXITCODE -ne 0) {
            Write-Host "  Installation failed. Install manually: dotnet tool install --global dotnet-reportgenerator-globaltool" -ForegroundColor Yellow
        } else {
            Write-Host "  reportgenerator installed." -ForegroundColor Green
        }
    }
}

Ensure-Solution
Initialize-Environment

switch ($Stage) {
    "fast" {
        Invoke-Restore
        Invoke-Build -NoRestore
        Write-BuildStamp -Stage "fast"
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
    "coverage" {
        Invoke-Restore
        Invoke-Build -NoRestore
        Invoke-Test -NoBuild -CollectCoverage
        Invoke-CoverageReport
    }
    "integration" {
        Invoke-Restore
        Invoke-Build -NoRestore
        Invoke-Test -NoBuild -CollectCoverage
        Invoke-ContainerTest -NoBuild -CollectCoverage
        Invoke-CoverageReport
    }
    "ci" {
        Invoke-Restore
        Invoke-Build -NoRestore
        Invoke-Test -NoBuild -CollectCoverage
        Invoke-Format -VerifyOnly
        Write-BuildStamp -Stage "ci"
    }
    "format" {
        Invoke-Format
    }
    "setup" {
        Invoke-Setup
    }
    "tools" {
        Invoke-Tools
    }
    "local-up" {
        Invoke-LocalUp
    }
    "local-down" {
        Invoke-LocalDown
    }
    default {
        throw "Unknown stage '$Stage'."
    }
}

Write-Host "Stage '$Stage' completed successfully." -ForegroundColor Green
