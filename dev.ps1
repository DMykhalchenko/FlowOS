param(
    [Parameter(Position = 0)]
    [ValidateSet("fast", "build", "test", "coverage", "integration", "e2e", "ci", "format", "security", "setup", "tools", "local", "local-up", "local-down", "demo", "demo-up", "demo-down", "demo-reset")]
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

# SCA (software composition analysis) — on-demand vulnerable-dependency scan against the GitHub Advisory
# DB (#2395). Complements the standing Dependabot scan (.github/dependabot.yml). Non-blocking by default
# per repo convention; set FLOWOS_HOOK_SECURITY=1 to fail on findings (e.g. in a gate).
function Invoke-Security {
    Invoke-Step -Name "Security scan (vulnerable NuGet packages)" -Action {
        $output = & dotnet list $solutionPath package --vulnerable --include-transitive 2>&1
        $output | ForEach-Object { Write-Host $_ }
        $vulnerable = $output | Select-String -Pattern "has the following vulnerable" -Quiet
        if ($vulnerable) {
            if ($env:FLOWOS_HOOK_SECURITY -eq "1") {
                throw "Vulnerable packages detected (see above)."
            }
            Write-Host "  [security] Vulnerable packages detected — non-blocking (set FLOWOS_HOOK_SECURITY=1 to enforce)." -ForegroundColor Yellow
        }
        else {
            Write-Host "  [security] No vulnerable packages." -ForegroundColor Green
        }
    }
}

function Test-PodmanAvailable {
    if (-not (Get-Command "podman" -ErrorAction SilentlyContinue)) { return $false }
    # On Windows check the Docker API named pipe first (7 ms) — podman compose uses it,
    # and it comes up before SSH on port 58667 after a machine restart.
    if ($IsWindows) {
        try {
            $pipe = [System.IO.Pipes.NamedPipeClientStream]::new('.', 'docker_engine', [System.IO.Pipes.PipeDirection]::InOut)
            $pipe.Connect(500)
            $pipe.Dispose()
            return $true
        } catch {}
    }
    # flowos-ops#531: `podman info` succeeds via libpod without DOCKER_HOST or a reachable
    # docker-compat socket at all — it proves the CLI works, not that Testcontainers (which needs
    # that socket) can connect. A stale socket file (or a shell with no XDG_RUNTIME_DIR, e.g. a bare
    # systemd unit) passed this check while every container test then failed in its fixture
    # constructor. Assert the actual claim: the socket exists AND answers a real connection —
    # mirroring ContainerRuntime.CanConnect on the flowos-ops side, so the two probes agree.
    if (-not $IsWindows) {
        $socket = $null
        if ($env:XDG_RUNTIME_DIR) {
            $candidate = Join-Path $env:XDG_RUNTIME_DIR "podman/podman.sock"
            if (Test-Path $candidate) { $socket = $candidate }
        }
        if (-not $socket -and (Test-Path "/run/podman/podman.sock")) { $socket = "/run/podman/podman.sock" }
        if (-not $socket) { return $false }

        try {
            $curl = & curl --silent --max-time 2 --unix-socket $socket "http://d/_ping" 2>$null
            return $LASTEXITCODE -eq 0 -and $curl -match "OK"
        } catch { return $false }
    }
    try {
        & podman info *>$null
        return $LASTEXITCODE -eq 0
    } catch { return $false }
}

function Invoke-Test {
    param(
        [switch]$NoBuild,
        [switch]$CollectCoverage
    )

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

    $podmanAvailable = Test-PodmanAvailable
    $testFilter = if ($podmanAvailable) {
        "Category!=RequiresDocker&Category!=RequiresE2E"
    } else {
        Write-Host "  [test filter] Podman not running — RequiresContainer excluded. Run './dev.ps1 integration' to include." -ForegroundColor DarkGray
        "Category!=RequiresContainer&Category!=RequiresDocker&Category!=RequiresE2E"
    }

    Invoke-Step -Name $stepName -Action {
        $dotnetArgs = @("test", $solutionPath, "-c", $Configuration, "--nologo", "-v", "minimal",
                        "--filter", $testFilter) + $noBuildArg + $coverageArgs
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
    $packageId = "FlowOS.Ops.CLI"
    $installed = dotnet tool list --global 2>$null | Where-Object { $_ -match "flowos\.ops\.cli" }

    # Resolve the ops source: local checkout -> FLOWOS_CLI_SOURCE NuGet feed -> error.
    $opsPath = if ($env:FLOWOS_OPS_PATH) {
        $env:FLOWOS_OPS_PATH
    } else {
        Join-Path $PSScriptRoot "../../Ligare-Method/flowos-ops"
    }
    $opsPath = if (Test-Path $opsPath) { (Resolve-Path $opsPath).Path } else { $null }

    if ($opsPath) {
        $nugetOut = Join-Path $PSScriptRoot ".tools/nuget"
        $cliProj  = Join-Path $opsPath "src/FlowOS.Ops.CLI/FlowOS.Ops.CLI.csproj"

        Invoke-Step -Name "Pack flowos CLI from local source" -Action {
            & dotnet pack $cliProj -c Release -o $nugetOut --no-build -v q
            if ($LASTEXITCODE -ne 0) {
                & dotnet build $cliProj -c Release -v q
                if ($LASTEXITCODE -ne 0) { throw "Build of FlowOS.Ops.CLI failed." }
                & dotnet pack $cliProj -c Release -o $nugetOut --no-build -v q
                if ($LASTEXITCODE -ne 0) { throw "Pack of FlowOS.Ops.CLI failed." }
            }
        }

        if ($installed) {
            Invoke-Step -Name "Update flowos CLI" -Action {
                & dotnet tool update --global $packageId --add-source $nugetOut
                if ($LASTEXITCODE -ne 0) { throw "dotnet tool update failed." }
            }
        } else {
            Invoke-Step -Name "Install flowos CLI" -Action {
                & dotnet tool install --global $packageId --add-source $nugetOut
                if ($LASTEXITCODE -ne 0) { throw "dotnet tool install failed." }
            }
        }
    } elseif ($env:FLOWOS_CLI_SOURCE) {
        $source = @("--add-source", $env:FLOWOS_CLI_SOURCE)
        if ($installed) {
            Invoke-Step -Name "Update flowos CLI" -Action {
                & dotnet tool update --global $packageId @source
                if ($LASTEXITCODE -ne 0) { throw "dotnet tool update failed." }
            }
        } else {
            Invoke-Step -Name "Install flowos CLI" -Action {
                & dotnet tool install --global $packageId @source
                if ($LASTEXITCODE -ne 0) { throw "dotnet tool install failed." }
            }
        }
    } else {
        throw "flowos-ops source not found. Set FLOWOS_OPS_PATH to the local flowos-ops checkout, or FLOWOS_CLI_SOURCE to a NuGet feed URL."
    }

    Write-Host ""
    Write-Host "flowos CLI ready." -ForegroundColor Green
    Write-Host "  Activate in this session: . ./scripts/tooling/activate.ps1" -ForegroundColor White
    Write-Host "  Then configure:           flowos init --repo-owner DMykhalchenko --repo-name FlowOS" -ForegroundColor White
}

function Invoke-ComposeUp {
    param([string]$ComposeFile)
    & podman-compose -f $ComposeFile up -d --build
    if ($LASTEXITCODE -ne 0) { throw "podman-compose up failed." }
}

function Invoke-ComposeDown {
    param([string]$ComposeFile, [switch]$RemoveVolumes)
    $volArg = if ($RemoveVolumes) { @("-v") } else { @() }
    & podman-compose -f $ComposeFile down @volArg
    if ($LASTEXITCODE -ne 0) { throw "podman-compose down failed." }
}

function Wait-PodmanSocket {
    param([int]$TimeoutSeconds)
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Seconds 2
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
    Invoke-Step -Name "Start local stack (podman-compose up)" -Action {
        Invoke-ComposeUp -ComposeFile "compose.yaml"
    }
}

function Invoke-LocalDown {
    Invoke-Step -Name "Stop local stack (podman-compose down)" -Action {
        Invoke-ComposeDown -ComposeFile "compose.yaml"
    }
}

function Invoke-DemoUp {
    Assert-ContainerRuntimeReady -Stage "demo-up"
    Invoke-Step -Name "Start demo stack (podman-compose -f compose.demo.yaml up)" -Action {
        Invoke-ComposeUp -ComposeFile "compose.demo.yaml"
    }
}

function Invoke-DemoDown {
    Invoke-Step -Name "Stop demo stack (podman-compose -f compose.demo.yaml down)" -Action {
        Invoke-ComposeDown -ComposeFile "compose.demo.yaml"
    }
}

function Invoke-DemoReset {
    Assert-ContainerRuntimeReady -Stage "demo-reset"
    Invoke-Step -Name "Reset demo stack (down -v + up)" -Action {
        Invoke-ComposeDown -ComposeFile "compose.demo.yaml" -RemoveVolumes
        Invoke-ComposeUp -ComposeFile "compose.demo.yaml"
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
    "format" {
        Invoke-Format
    }
    "security" {
        Invoke-Restore
        Invoke-Security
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
