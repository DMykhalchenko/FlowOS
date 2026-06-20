param(
    [Parameter(Position = 0)]
    [ValidateSet("fast", "build", "test", "coverage", "integration", "e2e", "ci", "format", "setup", "tools", "route", "local", "local-up", "local-down", "demo", "demo-up", "demo-down", "demo-reset")]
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

function Get-CiRouteDecision {
    # Returns the parsed ci route JSON object, or $null when routing is disabled or unavailable.
    # Opt-in via FLOWOS_CI_ROUTE=1. Set FLOWOS_CI_DIFF_BASE to override the merge base (default: main).
    if (-not $env:FLOWOS_CI_ROUTE) { return $null }

    $binary = Get-Command "flowos-github" -ErrorAction SilentlyContinue
    if (-not $binary) {
        Write-Host "  [ci route] flowos-github not on PATH — running all tests." -ForegroundColor DarkGray
        return $null
    }

    $diffBase = if ($env:FLOWOS_CI_DIFF_BASE) { $env:FLOWOS_CI_DIFF_BASE } else { "main" }
    $routeJson = & flowos-github ci route --diff-base $diffBase --format json 2>$null
    if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($routeJson)) {
        Write-Host "  [ci route] Routing failed — running all tests." -ForegroundColor DarkGray
        return $null
    }

    try {
        return $routeJson | ConvertFrom-Json
    } catch {
        Write-Host "  [ci route] Could not parse route output — running all tests." -ForegroundColor DarkGray
        return $null
    }
}

function Resolve-CiTestTargets {
    # Returns $null (run all), an empty array (skip all), or a string[] of .csproj paths (filtered run).
    param($Route)

    if ($null -eq $Route) { return $null }

    if ($Route.skipTests) {
        Write-Host "  [ci route] Docs-only change — skipping tests. ($($Route.skipReason))" -ForegroundColor DarkGray
        return @()
    }

    $globs = @($Route.testProjectGlobs)
    if ($globs.Count -eq 0) {
        Write-Host "  [ci route] Broad change — running all tests." -ForegroundColor DarkGray
        return $null
    }

    Write-Host "  [ci route] Affected modules: $($Route.affectedModules -join ', ')" -ForegroundColor DarkGray

    $projects = [System.Collections.Generic.List[string]]::new()
    foreach ($glob in $globs) {
        # Glob shape: "tests/Unit/FlowOS.Tests.Unit.Scheduling.*"
        $segments = $glob -split '/'
        $searchDir = ($segments[0..($segments.Count - 2)] -join [IO.Path]::DirectorySeparatorChar)
        $nameGlob = $segments[-1]  # e.g. "FlowOS.Tests.Unit.Scheduling.*"

        if (Test-Path -LiteralPath $searchDir) {
            Get-ChildItem -Path $searchDir -Filter "*.csproj" -Recurse -ErrorAction SilentlyContinue |
                Where-Object { $_.Directory.Name -like $nameGlob } |
                ForEach-Object { $projects.Add($_.FullName) }
        }
    }

    # Architecture tests are cheap and always run — they catch cross-module violations.
    Get-ChildItem -Path "tests\Architecture" -Filter "*.csproj" -Recurse -ErrorAction SilentlyContinue |
        ForEach-Object { if (-not $projects.Contains($_.FullName)) { $projects.Add($_.FullName) } }

    if ($projects.Count -eq 0) {
        Write-Host "  [ci route] No matching test projects found — running all tests." -ForegroundColor DarkGray
        return $null
    }

    Write-Host "  [ci route] Running $($projects.Count) project(s):" -ForegroundColor DarkGray
    $projects | ForEach-Object { Write-Host "    $_" -ForegroundColor DarkGray }
    return $projects.ToArray()
}

function Test-PodmanAvailable {
    if (-not (Get-Command "podman" -ErrorAction SilentlyContinue)) { return $false }
    try {
        & podman info *>$null
        return $LASTEXITCODE -eq 0
    } catch {
        return $false
    }
}

function Invoke-Test {
    param(
        [switch]$NoBuild,
        [switch]$CollectCoverage
    )

    $route = Get-CiRouteDecision
    $targets = Resolve-CiTestTargets -Route $route

    # Docs-only: skip tests entirely.
    if ($null -ne $targets -and $targets.Count -eq 0) {
        Write-Host "==> Test — skipped (docs-only change)" -ForegroundColor Cyan
        return
    }

    $coverageArgs = @()
    if ($CollectCoverage) {
        if (-not (Test-Path -LiteralPath $coverageResultsDir)) {
            New-Item -ItemType Directory -Path $coverageResultsDir -Force | Out-Null
        }
        $coverageArgs = @(
            "--collect:XPlat Code Coverage",
            "--logger:trx",
            "--results-directory", $coverageResultsDir
        )
    }

    $noBuildArg = if ($NoBuild) { @("--no-build") } else { @() }
    $stepName = if ($CollectCoverage) { "Test+Coverage ($Configuration)" } else { "Test ($Configuration)" }

    # RequiresContainer tests run when Podman is available — matches CiTestOperation.TestCategoryFilter
    # so the two never drift (#909). Graceful fallback excludes them with a warning when Podman is not running.
    $podmanAvailable = Test-PodmanAvailable
    $testFilter = if ($podmanAvailable) {
        "Category!=RequiresDocker&Category!=RequiresE2E"
    } else {
        Write-Host "  [test filter] Podman not running — RequiresContainer excluded. Run './dev.ps1 integration' to include." -ForegroundColor DarkGray
        "Category!=RequiresContainer&Category!=RequiresDocker&Category!=RequiresE2E"
    }

    Invoke-Step -Name $stepName -Action {
        if ($null -ne $targets) {
            # Filtered run: invoke dotnet test per project (solution-level --filter can't scope projects).
            foreach ($proj in $targets) {
                $dotnetArgs = @("test", $proj, "-c", $Configuration, "--nologo", "-v", "minimal",
                                "--filter", $testFilter) + $noBuildArg + $coverageArgs
                Invoke-DotNet -Arguments $dotnetArgs
            }
        } else {
            # Full run.
            $dotnetArgs = @("test", $solutionPath, "-c", $Configuration, "--nologo", "-v", "minimal",
                            "--filter", $testFilter) + $noBuildArg + $coverageArgs
            Invoke-DotNet -Arguments $dotnetArgs
        }
    }
}

function Invoke-CiRoute {
    $binary = Get-Command "flowos-github" -ErrorAction SilentlyContinue
    if (-not $binary) {
        Write-Host "flowos-github not found on PATH. Run './dev.ps1 tools' and '. ./scripts/tooling/activate.ps1' first." -ForegroundColor Yellow
        return
    }

    $diffBase = if ($env:FLOWOS_CI_DIFF_BASE) { $env:FLOWOS_CI_DIFF_BASE } else { "main" }

    Invoke-Step -Name "CI Route (diff-base: $diffBase)" -Action {
        & flowos-github ci route --diff-base $diffBase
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

    $dotnetArgs = @("test", $solutionPath, "-c", $Configuration, "--nologo", "-v", "minimal", "--filter", "Category=RequiresContainer")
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

# The compose lifecycle (run/down/reset for local & demo) lives in the `flowos-github deploy` tool
# (ADR-0008: deployment is tool-driven; dev.ps1 holds no orchestration logic). These stages are thin
# wrappers that shell out to the published tool, preserving the familiar `./dev.ps1 <stage>` muscle memory.
function Invoke-Deploy {
    param(
        [Parameter(Mandatory = $true)]
        [string[]]$DeployArgs
    )

    $exe = if ($IsWindows) { "flowos-github.exe" } else { "flowos-github" }
    $tool = Join-Path $repoRoot ".flowos-tooling/bin/$exe"
    if (-not (Test-Path -LiteralPath $tool)) {
        throw "flowos-github not found at '$tool'. Run ./dev.ps1 tools to publish the local tools first."
    }

    & $tool @DeployArgs
    if ($LASTEXITCODE -ne 0) {
        throw "flowos-github $($DeployArgs -join ' ') failed."
    }
}

# The compose stack (Postgres + app) needs a running container runtime. Without this preflight,
# `deploy run` fails deep inside compose with an opaque error when Podman/Docker is not up (#1200).
function Wait-PodmanSocket {
    param([int]$TimeoutSeconds)
    # Get SSH port from the default connection so we can TCP-check it (fast) before the
    # more expensive `podman info` call. This avoids a ~5 s SSH timeout per poll tick.
    $sshPort = $null
    try {
        $inspect = & podman machine inspect 2>$null | ConvertFrom-Json
        $sshPort = $inspect.SSHConfig.Port
    } catch {}

    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Seconds 2
        if ($sshPort) {
            $tcp = [System.Net.Sockets.TcpClient]::new()
            try { $tcp.Connect('127.0.0.1', $sshPort); $portOpen = $true } catch { $portOpen = $false } finally { $tcp.Dispose() }
            if (-not $portOpen) { continue }  # SSH not listening yet — skip the slower podman info
        }
        if (Test-PodmanAvailable) {
            Write-Host "  Podman socket ready." -ForegroundColor Green
            return $true
        }
    }
    return $false
}

function Assert-ContainerRuntimeReady {
    param([string]$Stage)
    if (Test-PodmanAvailable) { return }

    # Windows + WSL: recover from a dead or stopped Podman machine automatically.
    if ($IsWindows -and (Get-Command "podman" -ErrorAction SilentlyContinue)) {
        try { $machines = & podman machine list --format json 2>$null | ConvertFrom-Json } catch { $machines = @() }

        $runningMachines = @($machines | Where-Object { $_.Running -eq $true })
        $stoppedMachines = @($machines | Where-Object { $_.Running -ne $true })

        if ($runningMachines) {
            # Machine says running but podman info failed — it may have just started.
            # Wait up to 20 s before resorting to a harder reset.
            Write-Host "  Podman socket unreachable but machine reports running — waiting up to 20 s..." -ForegroundColor Yellow
            if (Wait-PodmanSocket -TimeoutSeconds 20) { return }

            # Still dead. WSL networking stack is stuck; restart the machine cleanly.
            Write-Host "  Socket still unreachable. Restarting Podman machine..." -ForegroundColor Yellow
            & podman machine stop 2>$null
            Start-Sleep -Seconds 3
            & podman machine start 2>$null
            if (Wait-PodmanSocket -TimeoutSeconds 45) { return }
        } elseif ($stoppedMachines) {
            Write-Host "  Podman machine stopped. Starting..." -ForegroundColor Yellow
            & podman machine start 2>$null
            if (Wait-PodmanSocket -TimeoutSeconds 45) { return }
        }
    }

    $start = if ($IsWindows) { "podman machine start" } else { "systemctl --user start podman.socket  (or: podman machine start)" }
    throw "Container runtime is not running, so './dev.ps1 $Stage' cannot start the database container. Start Podman first: $start"
}

function Invoke-LocalUp {
    Assert-ContainerRuntimeReady -Stage "local-up"
    Invoke-Step -Name "Start local stack (flowos-github deploy run --env local)" -Action {
        Invoke-Deploy @("deploy", "run", "--env", "local")
    }
}

function Invoke-LocalDown {
    Invoke-Step -Name "Stop local stack (flowos-github deploy down --env local)" -Action {
        Invoke-Deploy @("deploy", "down", "--env", "local")
    }
}

function Invoke-DemoUp {
    Assert-ContainerRuntimeReady -Stage "demo-up"
    Invoke-Step -Name "Start demo stack (flowos-github deploy run --env demo)" -Action {
        Invoke-Deploy @("deploy", "run", "--env", "demo")
    }
}

function Invoke-DemoDown {
    Invoke-Step -Name "Stop demo stack (flowos-github deploy down --env demo)" -Action {
        Invoke-Deploy @("deploy", "down", "--env", "demo")
    }
}

function Invoke-DemoReset {
    Assert-ContainerRuntimeReady -Stage "demo-reset"
    Invoke-Step -Name "Reset & reseed demo stack (flowos-github deploy reset --env demo)" -Action {
        Invoke-Deploy @("deploy", "reset", "--env", "demo")
    }
}

function Invoke-E2ETest {
    param([switch]$NoBuild)

    $e2eProject = Join-Path $repoRoot "tests\UI\FlowOS.UI.E2E.Tests\FlowOS.UI.E2E.Tests.csproj"

    Invoke-Step -Name "Container runtime check" -Action {
        $runtime = $null
        foreach ($candidate in @("podman", "docker")) {
            $cmd = Get-Command $candidate -ErrorAction SilentlyContinue
            if ($cmd) { $runtime = $candidate; break }
        }
        if (-not $runtime) {
            throw "No container runtime found. Install Podman or Docker and ensure it is on PATH."
        }
        & $runtime info *>$null
        if ($LASTEXITCODE -ne 0) {
            throw "$runtime daemon is not running. Start it before running E2E tests."
        }
        Write-Host "  Runtime: $runtime" -ForegroundColor DarkGray
    }

    Invoke-Step -Name "Start app stack (Podman Compose)" -Action {
        & podman-compose -f compose.yaml up -d --build
        if ($LASTEXITCODE -ne 0) {
            throw "podman-compose up failed."
        }

        $healthUrl = "http://localhost:8080/health/ready"
        $deadline = [datetime]::UtcNow.AddSeconds(90)
        Write-Host "  Waiting for $healthUrl ..." -ForegroundColor DarkGray
        $ready = $false
        while ([datetime]::UtcNow -lt $deadline) {
            try {
                $r = Invoke-WebRequest $healthUrl -UseBasicParsing -TimeoutSec 3 -ErrorAction Stop
                if ($r.StatusCode -lt 300) { $ready = $true; break }
            } catch {}
            Start-Sleep -Seconds 3
        }
        if (-not $ready) {
            throw "App did not become healthy at $healthUrl within 90 seconds."
        }
        Write-Host "  App ready." -ForegroundColor Green
    }

    $testError = $null
    try {
        $env:FLOWOS_E2E_BASE_URL = "http://localhost:8080"
        $dotnetArgs = @("test", $e2eProject, "-c", $Configuration, "--nologo", "-v", "normal",
                        "--filter", "Category=RequiresE2E")
        if ($NoBuild) { $dotnetArgs += "--no-build" }

        Invoke-Step -Name "E2E Tests ($Configuration)" -Action {
            & dotnet @dotnetArgs
            if ($LASTEXITCODE -ne 0) { throw "E2E tests failed." }
        }
    } catch {
        $testError = $_
    } finally {
        Invoke-Step -Name "Stop app stack (Podman Compose)" -Action {
            & podman-compose -f compose.yaml down
        }
    }

    if ($null -ne $testError) { throw $testError }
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

$gitleaksVersion = "8.18.4"

function Install-Gitleaks {
    $binDir = Join-Path $repoRoot ".flowos-tooling/bin"
    $exe = if ($IsWindows) { "gitleaks.exe" } else { "gitleaks" }
    $target = Join-Path $binDir $exe

    if (Test-Path -LiteralPath $target) {
        $existing = (& $target version 2>$null)
        if ($existing -and $existing.Trim() -eq $gitleaksVersion) {
            Write-Host "  gitleaks $gitleaksVersion already installed at: $target" -ForegroundColor DarkGray
            return
        }
    }

    $os = if ($IsWindows) { "windows" } elseif ($IsMacOS) { "darwin" } else { "linux" }
    $arch = switch ([System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture) {
        "X64" { "x64" }
        "Arm64" { "arm64" }
        "X86" { "x32" }
        "Arm" { "armv7" }
        default { "x64" }
    }
    $ext = if ($IsWindows) { "zip" } else { "tar.gz" }
    $asset = "gitleaks_${gitleaksVersion}_${os}_${arch}.$ext"
    $url = "https://github.com/gitleaks/gitleaks/releases/download/v${gitleaksVersion}/$asset"

    New-Item -ItemType Directory -Force -Path $binDir | Out-Null
    $tmp = Join-Path ([System.IO.Path]::GetTempPath()) $asset
    Write-Host "  Downloading $url" -ForegroundColor DarkGray
    try {
        Invoke-WebRequest -Uri $url -OutFile $tmp -UseBasicParsing
    }
    catch {
        Write-Host "  Download failed: $($_.Exception.Message). Install gitleaks $gitleaksVersion manually into $binDir." -ForegroundColor Yellow
        return
    }

    if ($IsWindows) {
        $extractDir = Join-Path ([System.IO.Path]::GetTempPath()) "gitleaks-$gitleaksVersion"
        if (Test-Path -LiteralPath $extractDir) { Remove-Item -Recurse -Force $extractDir }
        Expand-Archive -Path $tmp -DestinationPath $extractDir -Force
        Copy-Item -Force (Join-Path $extractDir $exe) $target
    }
    else {
        & tar -xzf $tmp -C $binDir $exe
        if ($LASTEXITCODE -ne 0) {
            Write-Host "  Extraction failed for $tmp." -ForegroundColor Yellow
            return
        }
        & chmod +x $target
    }
    Remove-Item -Force $tmp -ErrorAction SilentlyContinue
    Write-Host "  gitleaks $gitleaksVersion installed at: $target" -ForegroundColor Green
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

    Invoke-Step -Name "Install gitleaks (secret scanner for the pre-commit hook)" -Action {
        Install-Gitleaks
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
    "e2e" {
        Invoke-Restore
        Invoke-Build -NoRestore
        Invoke-E2ETest -NoBuild
    }
    "ci" {
        Invoke-Restore
        Invoke-Build -NoRestore
        Invoke-Test -NoBuild -CollectCoverage
        Invoke-Format -VerifyOnly
        Write-BuildStamp -Stage "ci"
    }
    "route" {
        Invoke-CiRoute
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
    "local" {
        Invoke-LocalUp
    }
    "local-up" {
        Invoke-LocalUp
    }
    "local-down" {
        Invoke-LocalDown
    }
    "demo" {
        Invoke-DemoUp
    }
    "demo-up" {
        Invoke-DemoUp
    }
    "demo-down" {
        Invoke-DemoDown
    }
    "demo-reset" {
        Invoke-DemoReset
    }
    default {
        throw "Unknown stage '$Stage'."
    }
}

Write-Host "Stage '$Stage' completed successfully." -ForegroundColor Green
