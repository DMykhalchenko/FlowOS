param(
    [Parameter(Position = 0)]
    [ValidateSet("fast", "guards", "build", "test", "coverage", "integration", "e2e", "dast", "ci", "ci-fast", "nightly", "canary", "history-secrets", "format", "lint", "security", "setup", "tools", "local", "local-up", "local-down", "demo", "demo-up", "demo-down", "demo-reset", "migration", "mutate")]
    [string]$Stage = "fast",

    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Debug",

    # Used only by the "migration" and "mutate" stages.
    [string]$Module,
    [string]$Name,

    # Used only by the "ci" stage (flowos-ops#2537, A1). `light` skips the integration test suites and
    # the Release publish check; `none` (flowos-ops#2878) runs only lint and the secret scan, for a change
    # made only of living-rules files. scripts/tooling/ci-scope.ps1 decides when a pull request qualifies. The
    # default is `full`, so every local run, the pre-push gate and the daemon pipeline are unchanged.
    [ValidateSet("full", "light", "none")]
    [string]$ChangeScope = "full"
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"

# Workaround: idle MSBuild worker nodes outlive a local build and pin ~200-500MB each; CI already sets this.
# Measured no latency cost (FlowOS.Web full rebuild 226s reuse vs 219s without) — remove when reuse pays off (#6524).
if (-not $env:MSBUILDDISABLENODEREUSE) { $env:MSBUILDDISABLENODEREUSE = "1" }

$solutionPath = "FlowOS.sln"
$coverageResultsDir = Join-Path "artifacts" "coverage"
$coverageReportDir  = Join-Path "artifacts" "coverage-report"
$repoRoot = (Resolve-Path $PSScriptRoot).Path
$toolingEnvScript = Join-Path $repoRoot "scripts\tooling\flowos-local-env.ps1"
$containerRuntimeScript = Join-Path $repoRoot "scripts/tooling/container-runtime.ps1"
$runnerCrashScript = Join-Path $repoRoot "scripts/tooling/runner-crash.ps1"
$cliToolScript = Join-Path $repoRoot "scripts/tooling/flowos-cli-tool.ps1"
$dotnetCaptureScript = Join-Path $repoRoot "scripts/tooling/dotnet-capture.ps1"
$nugetConfigPath = Join-Path $repoRoot "NuGet.Config"

if (-not (Test-Path -LiteralPath $containerRuntimeScript)) {
    throw "Container runtime helper not found: $containerRuntimeScript"
}
. $containerRuntimeScript

if (-not (Test-Path -LiteralPath $runnerCrashScript)) {
    throw "Runner-crash helper not found: $runnerCrashScript"
}
. $runnerCrashScript

if (-not (Test-Path -LiteralPath $cliToolScript)) {
    throw "CLI provisioning helper not found: $cliToolScript"
}
. $cliToolScript

if (-not (Test-Path -LiteralPath $dotnetCaptureScript)) {
    throw "dotnet-capture helper not found: $dotnetCaptureScript"
}
. $dotnetCaptureScript

$stepTimingScript = Join-Path $repoRoot "scripts/tooling/step-timing.ps1"
if (-not (Test-Path -LiteralPath $stepTimingScript)) {
    throw "Step-timing helper not found: $stepTimingScript"
}
. $stepTimingScript

# flowos-ops#2537: a stage that fails still says where its time went. `break` re-raises, so the exit
# code and the error text are exactly what they were without the trap.
trap {
    Write-StepTimingSummary -Stage $Stage -ChangeScope $ChangeScope
    break
}

function Invoke-Step {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Name,
        [Parameter(Mandatory = $true)]
        [scriptblock]$Action
    )

    Write-Host "==> $Name" -ForegroundColor Cyan
    Measure-StepTiming -Name $Name -Action $Action
}

# Repo-local-first resolution for a sudo-free-installed tool, same shape gitleaks already uses below:
# a tool `setup` installed itself lives in .flowos-tooling/bin and is checked before PATH, so `ci`
# runs the copy `setup` just provisioned even on a host whose PATH also carries a different (possibly
# stale, possibly sudo-installed) copy. Shared by every lint step that has a sudo-free installer
# (FlowOS#5087) instead of repeating the gitleaks lookup once per tool.
function Resolve-FlowOSTool {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Name
    )

    $exeSuffix = if ($IsWindows) { ".exe" } else { "" }
    $repoLocal = Join-Path $repoRoot ".flowos-tooling/bin/$Name$exeSuffix"
    if (Test-Path -LiteralPath $repoLocal) { return $repoLocal }

    $found = Get-Command "$Name$exeSuffix" -ErrorAction SilentlyContinue
    if (-not $found) { $found = Get-Command $Name -ErrorAction SilentlyContinue }
    if ($found) { return $found.Source }

    return $null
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

# Invoke-DotNetCaptured now lives in scripts/tooling/dotnet-capture.ps1 (dot-sourced above), so
# tests/Scripts/Test-DotNetCaptured.ps1 can dot-source the real function in isolation (#5086).

function Confirm-Solution {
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

# FlowOS#5256 — -StrictWarnings promotes this build's warnings to errors via FlowOsStrictWarnings,
# the lever Directory.Build.props already declares for exactly this. `ci` passes it; nothing else
# does, and it is deliberately NOT the default in Directory.Build.props: a local Debug build must
# keep compiling half-finished code (AGENTS.md → Development Rules).
#
# Why it belongs here at all: EnableNETAnalyzers + AnalysisLevel=latest mean the analyzer diagnostics
# ARE computed by this build already — measured 2026-09-06 with a deliberately unused private field,
# which produced CS0414 + RCS1213 + CA1823 from a plain `dotnet build` with no extra flag. Debug just
# did not GATE on them, so `dotnet format analyzers` compiled the solution a second time to gate on
# the same numbers. One compilation, same threshold, same diagnostics.
function Invoke-Build {
    param(
        [switch]$NoRestore,
        [switch]$StrictWarnings
    )

    $dotnetArgs = @("build", $solutionPath, "-c", $Configuration, "--nologo", "-v", "minimal")
    if ($NoRestore) {
        $dotnetArgs += "--no-restore"
    }
    if ($StrictWarnings) {
        $dotnetArgs += "-p:FlowOsStrictWarnings=true"
    }

    $buildStepName = if ($StrictWarnings) { "Build ($Configuration, warnings are errors)" } else { "Build ($Configuration)" }
    Invoke-Step -Name $buildStepName -Action {
        Invoke-DotNet -Arguments $dotnetArgs
    }
}

# flowos-ops#3198 — the architecture guards that read SOURCE TEXT only, in seconds instead of the whole project (2 min 16 s, measured 2026-11-28 on a 4-core host: 126 tests of
# 18 classes in 22 s against 1627 in 136 s). The list is tests/Architecture/FlowOS.Tests.Architecture/FastGuards.txt; what it does not cover is
# docs/process/fast-architecture-guards.md. A green `guards` is NOT a green Architecture project: run the project once, right before the PR, or leave it to CI.
# It builds only the test project (BuildProjectReferences=false) when that project is missing or older than its own sources: the guards read the working tree's text, not
# the application, so a stale application build does not change their answer. When the application was never built (no outputs to reference) it falls back to a normal build.
function Invoke-FastGuardRun {
    $project = "tests/Architecture/FlowOS.Tests.Architecture/FlowOS.Tests.Architecture.csproj"
    $projectDir = Split-Path -Parent $project
    $listPath = Join-Path $projectDir "FastGuards.txt"
    $names = @(Get-Content -LiteralPath $listPath | ForEach-Object { $_.Trim() } | Where-Object { $_ -and -not $_.StartsWith("#") })
    if ($names.Count -eq 0) { throw "FastGuards.txt names no guard class: $listPath" }
    $filter = ($names | ForEach-Object { "FullyQualifiedName~$_" }) -join "|"

    $dll = Join-Path $projectDir "bin/$Configuration/net10.0/FlowOS.Tests.Architecture.dll"
    $newest = Get-ChildItem -LiteralPath $projectDir -Recurse -File -Include *.cs, *.txt, *.csproj, *.json |
        Where-Object { $_.FullName -notmatch "[\\/](bin|obj)[\\/]" } |
        Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
    $stale = -not (Test-Path -LiteralPath $dll) -or ($null -ne $newest -and (Get-Item -LiteralPath $dll).LastWriteTimeUtc -lt $newest.LastWriteTimeUtc)

    if ($stale) {
        Invoke-Step -Name "Build the architecture test project only ($Configuration)" -Action {
            & dotnet build $project -c $Configuration --nologo -v minimal -p:BuildProjectReferences=false
            if ($LASTEXITCODE -ne 0) {
                Write-Host "  [guards] no application outputs to reference (never built?) — building the project with its references, once." -ForegroundColor Yellow
                Invoke-DotNet -Arguments @("build", $project, "-c", $Configuration, "--nologo", "-v", "minimal")
            }
        }
    }

    Invoke-Step -Name "Architecture guards that read source text ($($names.Count) classes)" -Action {
        Invoke-DotNet -Arguments @("test", $project, "-c", $Configuration, "--no-build", "--nologo", "-v", "minimal", "--filter", $filter)
    }
    Write-Host "  [guards] SUBSET: $($names.Count) guard classes that read source text. NOT covered: the guards that reflect over the built application (handler scope, DI lifetimes, ...) — see docs/process/fast-architecture-guards.md. Run the whole project once before the PR: dotnet test $project" -ForegroundColor Yellow
}

# FlowOS#5215 — the gate must build what SHIPS. The Containerfile publishes Release, where Directory.Build.props
# turns warnings into errors; on 2026-09-06 a CS8618 merged with a green Debug `ci` and left `main` undeployable.
#
# #11154: `ci` therefore builds the solution ONCE, in Release with strict warnings, and tests that build. This
# check then only assembles the publish output from it (`--no-build`) and asserts the file the Containerfile
# asserts. It does not pass `-r linux-x64`: a solution cannot be built for one runtime, and a publish for one
# would compile Web a second time. With `-Configuration Debug` there is no Release build to reuse, so it
# compiles one, the container's own way.
#
# It is the LAST step of `ci`: a cheaper check should fail first (#4204).
function Invoke-ReleasePublishCheck {
    param([switch]$NoBuild)

    $publishDir = Join-Path ([System.IO.Path]::GetTempPath()) "flowos-ci-publish-$PID"

    $buildArgs = if ($NoBuild) { @("--no-build") } else { @("-r", "linux-x64", "--self-contained", "false") }

    Invoke-Step -Name "Release publish (the container's own build of src/Web/FlowOS.Web)" -Action {
        try {
            Invoke-DotNet -Arguments (@(
                    "publish", "./src/Web/FlowOS.Web/FlowOS.Web.csproj",
                    "-c", "Release", "-o", $publishDir, "--nologo", "-v", "minimal") + $buildArgs)

            # The Containerfile's own `test -f` assert, kept verbatim in meaning: a publish that exits
            # 0 without writing the Blazor bundle produces an image that serves no app, and the exit
            # code alone does not say so.
            $bundle = Join-Path $publishDir "wwwroot/_framework/blazor.web.js"
            if (-not (Test-Path -LiteralPath $bundle)) {
                throw "Release publish exited 0 but did not write wwwroot/_framework/blazor.web.js — the container build asserts this file and would fail."
            }
        }
        finally {
            if (Test-Path -LiteralPath $publishDir) {
                Remove-Item -LiteralPath $publishDir -Recurse -Force -ErrorAction SilentlyContinue
            }
        }
    }
}

# FlowOS#5256 — -WhitespaceOnly runs the `whitespace` subcommand instead of the full `dotnet format`.
# Measured for #5256 on an 8-core host (FlowOS.sln, warm): full 2m12s / whitespace 0m32s / style 1m22s
# / analyzers 2m11s — i.e. the whole step IS the analyzers pass, and that pass is a second compilation
# of the solution for diagnostics the build already computed (see Invoke-Build above).
#
# `style` is dropped with it, and that costs nothing MEASURABLE rather than nothing in principle:
# `dotnet format style` gates at severity `warn`, and .editorconfig puts every IDE rule below it
# (`dotnet_analyzer_diagnostic.category-Style.severity = suggestion`, and no IDE#### code is raised
# individually). Every warn-or-above declaration there is a CS/CA/RCS code, which is the build's.
# If an IDE rule is ever raised to `warning`, this step no longer covers it — add
# `-p:EnforceCodeStyleInBuild=true` to the `ci` build at that point rather than restoring the pass.
#
# Whitespace stays because it is the one thing the build genuinely does not see: it is a text pass,
# not a diagnostic, and .editorconfig's charset/EOL rules are what it enforces.
#
# The honest limit on "same diagnostics": a rule CAN be visible to `dotnet format analyzers` and not
# to the build — docs/process/build-warning-audit.md measured exactly one, RCS1139 (88 violations
# across 55 files under the format pass, NOTHING at build time). It is `severity = none` in
# .editorconfig and has been since flowos-ops#797/#803, so no such rule gates anything today; but
# raising a format-only rule to `warning` would now be silently inert instead of red. That is the
# trade this step makes, and it is the thing to re-check before raising one.
function Invoke-Format {
    param(
        [switch]$VerifyOnly,
        [switch]$WhitespaceOnly
    )

    $dotnetArgs = @("format")
    if ($WhitespaceOnly) {
        $dotnetArgs += "whitespace"
    }
    $dotnetArgs += @($solutionPath, "--verbosity", "minimal")
    if ($VerifyOnly) {
        $dotnetArgs += "--verify-no-changes"
    }

    $formatScope = if ($WhitespaceOnly) { " (whitespace)" } else { "" }
    $stepName = if ($VerifyOnly) { "Format Check$formatScope (verify-no-changes)" } else { "Format$formatScope" }
    Invoke-Step -Name $stepName -Action {
        Invoke-DotNet -Arguments $dotnetArgs
    }
}

# PSScriptAnalyzer over every tracked .ps1 file (FlowOS#4204). Rule set and exclusions, each with its
# own reason, live in PSScriptAnalyzerSettings.psd1 — not repeated here.
#
# Baseline measured 2026-08-19: 206 findings on default rules, 195 of them from four rules excluded in
# the settings file for stated repo-convention reasons. The remaining 11 were real and are fixed, not
# suppressed. dev.ps1 and .githooks/*.ps1 are the priority surface (FlowOS#4204's DoD) and are BLOCKING
# here unconditionally — a finding there always throws. scripts/tooling and tests/Scripts may still lag
# (5 findings there today, all PSUseSingularNouns/PSUseShouldProcessForStateChangingFunctions on
# internal-only functions) and are visible but non-blocking unless -Enforce or FLOWOS_HOOK_LINT=1.
$lintPriorityFiles = @("dev.ps1", ".githooks/pre-commit.ps1", ".githooks/pre-push.ps1")

function Invoke-Lint {
    param([switch]$Enforce)

    Invoke-Step -Name "Lint (PSScriptAnalyzer)" -Action {
        if (-not (Get-Module -ListAvailable -Name PSScriptAnalyzer)) {
            # An unadorned skip-and-return here is an empty guard: on a host missing the module, `ci`
            # would report the lint step green regardless of what the priority surface actually
            # contains — a gate that decides nothing is not a gate. Caught in review (Zenbook, #4204):
            # zenbook is a build node with no module installed, so its own `ci` run never checked
            # dev.ps1/.githooks here while looking identical to a clean pass.
            #
            # Unconditional throw, NOT gated behind -Enforce/FLOWOS_HOOK_LINT: those two only ever
            # govern the advisory non-priority surface (scripts/tooling, tests/Scripts). The priority
            # surface is unconditionally blocking a few lines below when the tool DOES run, so a missing
            # tool has to be unconditionally blocking too, or that guarantee has a silent bypass — and
            # `ci` deliberately calls this WITHOUT -Enforce (see the "ci" stage comment), so gating the
            # throw on -Enforce would leave that exact call sailing straight past a missing module.
            Write-Host "  [lint] SKIPPED — PSScriptAnalyzer module not installed." -ForegroundColor Yellow
            throw "PSScriptAnalyzer module not installed — cannot verify the priority surface (dev.ps1, .githooks/*.ps1). Install with: Install-Module PSScriptAnalyzer -Scope CurrentUser"
        }

        $settingsPath = Join-Path $repoRoot "PSScriptAnalyzerSettings.psd1"
        $absolutePaths = (& git -C $repoRoot ls-files "*.ps1") | ForEach-Object { Join-Path $repoRoot $_ }

        # One pipelined call rather than a per-file loop (Zenbook, PR review) — Invoke-ScriptAnalyzer's
        # -Path takes ValueFromPipeline, so piping the whole file list runs it once per file internally
        # and returns one combined result set.
        $findings = $absolutePaths | Invoke-ScriptAnalyzer -Settings $settingsPath
        Write-StepCount -Checked $absolutePaths.Count -Failed @($findings | ForEach-Object { $_.ScriptPath } | Sort-Object -Unique).Count

        $priorityFindings = @()
        $otherFindings = @()
        foreach ($finding in $findings) {
            $relativePath = [System.IO.Path]::GetRelativePath($repoRoot, $finding.ScriptPath) -replace '\\', '/'
            Write-Host "  ${relativePath}:$($finding.Line)  $($finding.RuleName)  $($finding.Message)" -ForegroundColor Yellow
            if ($lintPriorityFiles -contains $relativePath) {
                $priorityFindings += $finding
            }
            else {
                $otherFindings += $finding
            }
        }

        if ($priorityFindings.Count -gt 0) {
            throw "PSScriptAnalyzer found $($priorityFindings.Count) finding(s) in the priority surface (dev.ps1, .githooks/*.ps1) — always blocking."
        }

        if ($otherFindings.Count -gt 0) {
            if ($Enforce -or $env:FLOWOS_HOOK_LINT -eq "1") {
                throw "PSScriptAnalyzer found $($otherFindings.Count) finding(s) outside the priority surface (see above)."
            }
            Write-Host "  [lint] $($otherFindings.Count) finding(s) outside the priority surface (scripts/tooling, tests/Scripts) — non-blocking per FlowOS#4204 (set FLOWOS_HOOK_LINT=1 to enforce everywhere)." -ForegroundColor Yellow
        }
        else {
            Write-Host "  [lint] No PSScriptAnalyzer findings." -ForegroundColor Green
        }
    }

    Invoke-ShellLint
    Invoke-MarkdownLint
    Invoke-YamlLint
    Invoke-PythonLint
    Invoke-WebAssetLint
}

# shellcheck + shfmt over every tracked .sh file (FlowOS#4203). All 19 today are the .claude/hooks/
# guardrails — the layer that blocks process violations at author time — and a quoting bug in one of
# them fails OPEN silently, which is the worst failure mode a guard has (canon-remind was mute for
# months, #2545, and every check said it was fine). Unlike PSScriptAnalyzer above there is no
# advisory/priority split: the whole tracked .sh surface IS the priority surface, so both tools are
# unconditionally blocking. shfmt's indent convention (2-space, matching every file as already
# written) is recorded in .editorconfig, which shfmt reads natively — no separate shfmt config file.
# Baseline measured 2026-08-19: 0 shellcheck findings; shfmt needed only 2 files reformatted
# (filter-build-output.sh, session-bootstrap.sh — multi-statement case clauses collapsed onto one
# line), fixed rather than left unformatted.
function Invoke-ShellLint {
    Invoke-Step -Name "Lint (shellcheck + shfmt)" -Action {
        $shellFiles = & git -C $repoRoot ls-files "*.sh"
        if (-not $shellFiles) {
            Write-Host "  [shell lint] No tracked .sh files." -ForegroundColor DarkGray
            return
        }
        $absolutePaths = @($shellFiles | ForEach-Object { Join-Path $repoRoot $_ })

        # Same reasoning as the PSScriptAnalyzer missing-module check above: a skip-and-return here
        # would report this step green on a host that checked nothing, which is a gate that decides
        # nothing. Unconditional throw, not gated behind -Enforce/FLOWOS_HOOK_LINT — those only ever
        # governed the PSScriptAnalyzer advisory surface, which shell lint has none of.
        $shellcheck = Resolve-FlowOSTool -Name "shellcheck"
        if (-not $shellcheck) {
            Write-Host "  [shell lint] SKIPPED — shellcheck not installed." -ForegroundColor Yellow
            throw "shellcheck not installed — cannot verify $($absolutePaths.Count) tracked .sh file(s). Run: ./dev.ps1 setup (installs a sudo-free static binary into .flowos-tooling/bin), or: sudo apt-get install -y shellcheck (see https://github.com/koalaman/shellcheck#installing)"
        }
        $shfmt = Resolve-FlowOSTool -Name "shfmt"
        if (-not $shfmt) {
            Write-Host "  [shell lint] SKIPPED — shfmt not installed." -ForegroundColor Yellow
            throw "shfmt not installed — cannot verify formatting of $($absolutePaths.Count) tracked .sh file(s). Run: ./dev.ps1 setup (installs a sudo-free static binary into .flowos-tooling/bin), or: sudo apt-get install -y shfmt (see https://github.com/mvdan/sh#shfmt)"
        }

        $shellcheckRun = Invoke-NativeCaptured { & $shellcheck @absolutePaths }
        if ($shellcheckRun.ExitCode -ne 0) {
            Write-StepCount -Checked $absolutePaths.Count -Failed (Get-FailedFileCount -Output $shellcheckRun.Output -Files @($shellFiles) -Root $repoRoot)
            throw "shellcheck found finding(s) in tracked .sh files (see above) — always blocking. Suppress a specific line with a '# shellcheck disable=SCxxxx' comment and a reason, never a blanket disable."
        }

        $unformatted = & $shfmt -l @absolutePaths
        Write-StepCount -Checked $absolutePaths.Count -Failed @($unformatted).Where({ $_ }).Count
        if ($unformatted) {
            $unformatted | ForEach-Object { Write-Host "  $_  not shfmt-formatted" -ForegroundColor Yellow }
            throw "shfmt found $($unformatted.Count) unformatted .sh file(s) (see above) — always blocking. Run: shfmt -w <file>"
        }

        Write-Host "  [shell lint] No shellcheck or shfmt findings ($($absolutePaths.Count) file(s))." -ForegroundColor Green
    }
}

# markdownlint over docs/ plus AGENTS.md/CLAUDE.md/README.md/CONTRIBUTING.md (FlowOS#4202). docs/ is
# 448 tracked .md files and the project's own source-of-truth tree (AGENTS.md ranks docs/architecture
# and docs/domain above memory and assumptions), and until now nothing checked any of it.
# .markdownlint-cli2.jsonc holds the rule set and its own baseline — deliberately five structural
# rules that catch something actually BROKEN (a dead link, a missing anchor, a skipped heading level),
# not the ~24,000-finding style backlog the default rule set would have dumped on day one. Like shell
# lint above, no advisory/priority split: the whole surface in scope IS the priority surface,
# unconditionally blocking. Baseline measured 2026-08-20: 0 findings across all five rules, all 454
# files (docs/ + the four root docs; the repo-root /_archive was excluded then and deleted outright in
# #4348) — the gate starts already green, not with a backlog to clear.
#
# Pinned as an exact devDependency in package.json and resolved from node_modules, never a global
# `npm install -g` — same reasoning as stylelint/eslint below (measured, not assumed: a peer review
# caught the first version of this gate recommending a global install, which drifts version-to-version
# per host and, worse here, silently produces a WRONG answer rather than a missing-tool error — the
# newest markdownlint-cli2 (0.18.0+) requires Node >=20, and a global install on a Node 18 host (a
# real registered build node) installs anyway since npm treats `engines` as advisory, then dies with a
# raw SyntaxError instead of this function's clear throw). Pinned to 0.17.2, the newest release still
# on the Node >=18 line — js-yaml/markdown-it, its two vulnerable transitive deps at that version, are
# forced to patched releases via package.json's `overrides` rather than accepting the finding, so this
# stays on the Node-18-compatible major without carrying a known CVE.
function Invoke-MarkdownLint {
    Invoke-Step -Name "Lint (markdownlint)" -Action {
        # Same reasoning as the stylelint/eslint missing-tool check below: a skip-and-return here would
        # report this step green on a host that checked nothing.
        if (-not (Get-Command node -ErrorAction SilentlyContinue)) {
            Write-Host "  [markdown lint] SKIPPED — node not installed." -ForegroundColor Yellow
            throw "node not installed — cannot verify docs/. Install Node.js 18+ (https://nodejs.org), then run: npm ci"
        }

        $markdownlintEntry = Join-Path $repoRoot "node_modules/markdownlint-cli2/markdownlint-cli2-bin.mjs"
        if (-not (Test-Path -LiteralPath $markdownlintEntry)) {
            Write-Host "  [markdown lint] SKIPPED — markdownlint-cli2 not installed." -ForegroundColor Yellow
            throw "markdownlint-cli2 not installed — run: npm ci  (it is a pinned devDependency in package.json; ./dev.ps1 setup installs it too)"
        }

        # Push-Location, not a --config flag: .markdownlint-cli2.jsonc carries globs/ignores as well as
        # rule config (markdownlint-cli2's own --config only accepts the narrower rule-only shape), and
        # its auto-discovery walks up from the process's CWD — cwd-independence here means running FROM
        # repo root, the same goal eslint's --config flag serves below by a different mechanism.
        Push-Location $repoRoot
        try {
            $markdownRun = Invoke-NativeCaptured { & node $markdownlintEntry }
            $exit = $markdownRun.ExitCode
        }
        finally {
            Pop-Location
        }

        # markdownlint-cli2 prints "Linting: N file(s)" itself; its globs live in .markdownlint-cli2.jsonc,
        # so the count is read from the tool rather than re-derived here (and silently drifting from it).
        if (($markdownRun.Output -join "`n") -match 'Linting: (?<n>\d+) file') {
            $markdownChecked = [int]$Matches.n
            $markdownFailed = if ($exit -eq 0) { 0 } else { Get-FailedFileCount -Output $markdownRun.Output -Files @(& git -C $repoRoot ls-files "*.md") -Root $repoRoot }
            Write-StepCount -Checked $markdownChecked -Failed $markdownFailed
        }
        if ($exit -ne 0) {
            throw "markdownlint found finding(s) in docs/ (see above) — always blocking. Rule set and baseline are in .markdownlint-cli2.jsonc."
        }

        Write-Host "  [markdown lint] No markdownlint findings." -ForegroundColor Green
    }
}

# yamllint over every tracked .yaml/.yml file (FlowOS#4201). Ten files carry real operational
# meaning — compose.yaml (what a deploy reads), .sops.yaml, .hadolint.yaml, .github/dependabot.yml,
# the five GitHub issue-template forms (a malformed one degrades silently: GitHub just stops
# offering the form), and .yamllint.yml itself — and none was checked by anything before this. Rule
# set and its own baseline are in .yamllint.yml, not repeated here. Like shell lint and markdownlint
# above, no advisory/priority split: the whole tracked YAML surface IS the priority surface,
# unconditionally blocking. Baseline measured 2026-08-20: 0 findings across all 10 files once
# line-length/document-start were relaxed to match the corpus's own established style (five
# ISSUE_TEMPLATE files' redundant trailing blank line was a real finding, fixed rather than
# excluded). Named `.yamllint.yml`, not the extension-less `.yamllint` yamllint also recognises, so
# the config is itself tracked YAML and the glob below lints it rather than needing a stated
# exclusion for it.
#
# actionlint is deliberately not part of this gate — this repo has no .github/workflows at all, by
# design (deployment is command-driven, not GitHub Actions).
#
# --strict (Zenbook, PR review #4246): without it, yamllint exits 0 on every WARNING-level default
# rule (truthy, comments, comments-indentation, document-start) — only errors fail the process. So a
# `privileged: yes` landing in compose.yaml would print a warning and this step would still report
# green two lines under it, exactly the "gate that checks less than it says" shape #2545/flowos-ops
# #916 are about. Measured: `--strict` over the current 10-file corpus still exits 0, so there is no
# baseline to pay down turning it on.
#
# yamllint is a Python tool, installed system-wide (pipx/apt/pip) rather than pinned via a repo-local
# manifest the way node-based markdownlint/stylelint/eslint are — there is no Python devDependency
# equivalent in this repo today; `Invoke-Setup` below provisions it via pipx. A missing tool throws
# rather than skips, same reasoning as the shellcheck/shfmt/PSScriptAnalyzer missing-tool checks
# above: a skip-and-return here would report this step green on a host that checked nothing.
function Invoke-YamlLint {
    Invoke-Step -Name "Lint (yamllint)" -Action {
        $yamlFiles = @(& git -C $repoRoot ls-files "*.yaml" "*.yml")
        # Same reasoning as the missing-tool checks below: git failing (absent, corrupt index) must
        # not read as "no YAML files" — that silently reports this step green having checked nothing
        # (Zenbook, PR review #4246).
        if ($LASTEXITCODE -ne 0) {
            throw "git ls-files failed (exit $LASTEXITCODE) — cannot enumerate tracked .yaml/.yml files."
        }
        if (-not $yamlFiles) {
            Write-Host "  [yaml lint] No tracked .yaml/.yml files." -ForegroundColor DarkGray
            return
        }

        $yamllint = Resolve-FlowOSTool -Name "yamllint"
        if (-not $yamllint) {
            Write-Host "  [yaml lint] SKIPPED — yamllint not installed." -ForegroundColor Yellow
            throw "yamllint not installed — cannot verify $($yamlFiles.Count) tracked .yaml/.yml file(s). Run: ./dev.ps1 setup (installs it sudo-free via pipx or uv), or: pipx install yamllint / sudo apt-get install -y yamllint / pip install yamllint"
        }

        $configPath = Join-Path $repoRoot ".yamllint.yml"
        # Checked explicitly rather than left for yamllint's own exit code to report (code-review
        # follow-up to #4246): a missing/unreadable config exits 1 with a raw Python
        # FileNotFoundError traceback, not 255 like a syntactically invalid one, so it would fall
        # into the generic "finding(s) in tracked .yaml/.yml files" branch below and send the reader
        # to inspect the linted files instead of noticing the config path itself is broken.
        if (-not (Test-Path -LiteralPath $configPath)) {
            throw "yamllint config not found at $configPath — expected .yamllint.yml at the repo root."
        }
        # @(...) here is load-bearing, not decorative (Zenbook, PR review #4246): with exactly one
        # tracked YAML file, `$yamlFiles | ForEach-Object {...}` yields a bare string, and splatting a
        # string with @absolutePaths below iterates it CHARACTER BY CHARACTER rather than passing one
        # path argument — verified with a stub yamllint: 1 path produced 125 single-character args.
        $absolutePaths = @($yamlFiles | ForEach-Object { Join-Path $repoRoot $_ })

        $yamlRun = Invoke-NativeCaptured { & $yamllint -c $configPath --strict @absolutePaths }
        $exit = $yamlRun.ExitCode
        if ($exit -ne 255) {
            Write-StepCount -Checked $yamlFiles.Count -Failed $(if ($exit -eq 0) { 0 } else { Get-FailedFileCount -Output $yamlRun.Output -Files @($yamlFiles) -Root $repoRoot })
        }
        # yamllint exits 255 when the CONFIG itself is invalid (measured), which is a different fault
        # than a finding in one of the linted files — reporting it as "found finding(s) in tracked
        # .yaml/.yml files" would send the reader to fix the wrong thing (Zenbook, PR review #4246).
        if ($exit -eq 255) {
            throw "yamllint reported an invalid config (see above) — check .yamllint.yml itself, not the linted files."
        }
        if ($exit -ne 0) {
            throw "yamllint found finding(s) in tracked .yaml/.yml files (see above) — always blocking. Rule set and baseline are in .yamllint.yml."
        }

        Write-Host "  [yaml lint] No yamllint findings ($($yamlFiles.Count) file(s))." -ForegroundColor Green
    }
}

# ruff (lint + format) over every tracked .py file (FlowOS#4205) — the 31 files under
# .claude/hooks/ that hold the ACTUAL logic of every guardrail; the .sh/.ps1 wrappers only forward
# stdin to them. Rule set, formatter line-length, and every relaxation's reason are in .ruff.toml,
# not repeated here. Like shell lint/yamllint above, no advisory/priority split — the whole tracked
# `.py` surface IS the priority surface, unconditionally blocking.
#
# Two checks, not one: `ruff format --check` (deterministic formatting) THEN `ruff check` (lint),
# same order and same reasoning as running shfmt before shellcheck — a file the formatter would
# still rewrite is reported as a formatting finding, not folded into the lint output where the
# fix isn't "run the formatter."
#
# Baseline measured 2026-08-20: formatting reached fixed-point in one pass (31 files reformatted,
# 0 on the second run); lint found 5 real findings (a `lambda` assigned to a name instead of a
# `def`, two imports placed mid-file for no functional reason, two files whose imports weren't
# isort-ordered) — all fixed, none excluded. Every one of the 15 hook test suites with a `.test.py`
# was run after both passes and stayed green — formatting/lint fixes here are style-only, not
# behavioural, and this is how that was verified rather than assumed.
#
# `ruff` is a Python tool, installed system-wide via pipx (same reasoning and same mechanism as
# yamllint below: a PEP 668 "externally managed" host refuses a bare `pip install --user` without
# `--break-system-packages`), not pinned via a repo-local manifest — same as yamllint, there is no
# Python `devDependency` equivalent here. `./dev.ps1 setup` provisions it; a missing tool throws
# rather than skips, same reasoning as every other missing-tool check in this file.
#
# **not in CI yet** — same gap and same reason as yamllint/stylelint/eslint above: the pipeline's
# `lint` step runs pinned tool container images chosen by the node binary (flowos-ops#1276), so a
# tool added to `dev.ps1` does not reach `flowos/ci` by being added here. Wiring it into CI is
# tracked alongside flowos-ops#1295.
function Invoke-PythonLint {
    Invoke-Step -Name "Lint (ruff)" -Action {
        $pyFiles = @(& git -C $repoRoot ls-files "*.py")
        if ($LASTEXITCODE -ne 0) {
            throw "git ls-files failed (exit $LASTEXITCODE) — cannot enumerate tracked .py files."
        }
        if (-not $pyFiles) {
            Write-Host "  [python lint] No tracked .py files." -ForegroundColor DarkGray
            return
        }

        $ruff = Resolve-FlowOSTool -Name "ruff"
        if (-not $ruff) {
            Write-Host "  [python lint] SKIPPED — ruff not installed." -ForegroundColor Yellow
            throw "ruff not installed — cannot verify $($pyFiles.Count) tracked .py file(s). Run: ./dev.ps1 setup (installs it sudo-free via pipx or uv), or: pipx install ruff / pip install ruff"
        }

        $configPath = Join-Path $repoRoot ".ruff.toml"
        if (-not (Test-Path -LiteralPath $configPath)) {
            throw "ruff config not found at $configPath — expected .ruff.toml at the repo root."
        }
        # @(...) is load-bearing, not decorative — same single-file splatting hazard yamllint's
        # equivalent line documents above (1 path would otherwise iterate character by character).
        $absolutePaths = @($pyFiles | ForEach-Object { Join-Path $repoRoot $_ })

        $ruffFormatRun = Invoke-NativeCaptured { & $ruff format --config $configPath --check @absolutePaths }
        if ($ruffFormatRun.ExitCode -ne 0) {
            Write-StepCount -Checked $pyFiles.Count -Failed (Get-FailedFileCount -Output $ruffFormatRun.Output -Files @($pyFiles) -Root $repoRoot)
            throw "ruff format found unformatted tracked .py file(s) (see above) — always blocking. Run: ruff format --config $configPath <file>"
        }

        $ruffCheckRun = Invoke-NativeCaptured { & $ruff check --config $configPath @absolutePaths }
        if ($ruffCheckRun.ExitCode -ne 0) {
            Write-StepCount -Checked $pyFiles.Count -Failed (Get-FailedFileCount -Output $ruffCheckRun.Output -Files @($pyFiles) -Root $repoRoot)
            throw "ruff found finding(s) in tracked .py files (see above) — always blocking. Rule set and baseline are in .ruff.toml."
        }

        Write-StepCount -Checked $pyFiles.Count -Failed 0
        Write-Host "  [python lint] No ruff findings ($($pyFiles.Count) file(s))." -ForegroundColor Green
    }
}

# stylelint + eslint over every tracked .css and .js file (FlowOS#4206). 136 CSS (133 scoped
# .razor.css plus wwwroot/css/{app,radzen-theme}.css and the Mini App sheet) and 32 JS (17 in
# wwwroot/js, the service worker, the Mini App bundle, 10 in the /verify CDP harness, lighthouserc.js,
# and this gate's own two config files). The rule sets
# and every disabled rule's reason live in stylelint.config.js / eslint.config.js — not repeated here.
#
# WHERE THIS RUNS. Locally and in `./dev.ps1 ci` only. The pipeline's own `lint` step is hadolint over
# the Containerfile and nothing else: it runs pinned tool CONTAINER IMAGES chosen by the node binary
# (flowos-ops#1276), so a tool added here does not reach CI by being added here. Measured, not assumed
# — run d94fdc57 on main, `lint` step, 3994ms, whose entire output is the hadolint image pull. Adding
# the two to the pipeline is flowos-ops#1295, and it is not a config edit there: a stock stylelint
# image carries no stylelint-config-standard and a stock eslint image no @eslint/js or globals, so the
# CI half needs an image that has this repo's devDependencies in it.
#
# Unlike PSScriptAnalyzer above there is no advisory/priority split — the whole tracked CSS/JS surface
# is shipped to a browser, so both tools are unconditionally blocking.
#
# Baseline measured 2026-08-20: stylelint 1593 findings over 132 of 136 files, of which 1584 came from
# sixteen rules turned off with stated reasons and 9 were real and fixed; eslint 21,
# all real, all fixed, no rule turned off. Both tools were then shown to REFUSE — a deliberately bad
# .css and .js each drew three findings and a non-zero exit, because a linter that has only ever
# reported "clean" has not yet demonstrated it can report anything else.
function Invoke-WebAssetLint {
    Invoke-Step -Name "Lint (stylelint + eslint)" -Action {
        $cssFiles = & git -C $repoRoot ls-files "*.css"
        $jsFiles = & git -C $repoRoot ls-files "*.js"
        if (-not $cssFiles -and -not $jsFiles) {
            Write-Host "  [web lint] No tracked .css or .js files." -ForegroundColor DarkGray
            return
        }

        # Same reasoning as the two missing-tool checks above: a skip-and-return here would report this
        # step green on a host that checked nothing. Both linters are pinned to an exact version in
        # package.json and run from node_modules rather than from whatever is on PATH — this host's
        # global eslint is 6.4.0 from the distro, four majors behind the config format used here, so a
        # PATH lookup would have silently linted with a different tool on every machine.
        if (-not (Get-Command node -ErrorAction SilentlyContinue)) {
            Write-Host "  [web lint] SKIPPED — node not installed." -ForegroundColor Yellow
            throw "node not installed — cannot verify $($cssFiles.Count) .css and $($jsFiles.Count) .js file(s). Install Node.js 18+ (https://nodejs.org), then run: npm ci"
        }

        $stylelintEntry = Join-Path $repoRoot "node_modules/stylelint/bin/stylelint.mjs"
        $eslintEntry = Join-Path $repoRoot "node_modules/eslint/bin/eslint.js"
        if (-not (Test-Path -LiteralPath $stylelintEntry) -or -not (Test-Path -LiteralPath $eslintEntry)) {
            Write-Host "  [web lint] SKIPPED — linters not installed." -ForegroundColor Yellow
            throw "stylelint/eslint not installed — run: npm ci  (they are pinned devDependencies in package.json; ./dev.ps1 setup installs them too)"
        }

        $cssPaths = @($cssFiles | ForEach-Object { Join-Path $repoRoot $_ })
        $stylelintRun = Invoke-NativeCaptured { & node $stylelintEntry @cssPaths }
        if ($stylelintRun.ExitCode -ne 0) {
            Write-StepCount -Checked $cssPaths.Count -Failed (Get-FailedFileCount -Output $stylelintRun.Output -Files @($cssFiles) -Root $repoRoot)
            throw "stylelint found finding(s) in tracked .css files (see above) — always blocking. Suppress a specific line with a '/* stylelint-disable-next-line <rule> */' comment and a reason, never a blanket disable."
        }

        $jsPaths = @($jsFiles | ForEach-Object { Join-Path $repoRoot $_ })
        # --config explicitly: ESLint 9+ searches for eslint.config.js upward from the PROCESS cwd,
        # not from the files it is given, so `pwsh /path/to/FlowOS/dev.ps1 ci` run from elsewhere
        # would fail to find it and report that as a lint FINDING — a blocking failure naming the
        # wrong cause. Every other step in this file is cwd-independent for the same reason.
        # (stylelint needs no equivalent: its config search starts from each linted file.)
        $eslintConfig = Join-Path $repoRoot 'eslint.config.js'
        $eslintRun = Invoke-NativeCaptured { & node $eslintEntry --config $eslintConfig @jsPaths }
        $eslintFailed = if ($eslintRun.ExitCode -eq 0) { 0 } else { Get-FailedFileCount -Output $eslintRun.Output -Files @($jsFiles) -Root $repoRoot }
        Write-StepCount -Checked ($cssPaths.Count + $jsPaths.Count) -Failed $eslintFailed
        if ($eslintRun.ExitCode -ne 0) {
            throw "eslint found finding(s) in tracked .js files (see above) — always blocking. Suppress a specific line with an '// eslint-disable-next-line <rule>' comment and a reason, never a blanket disable."
        }

        Write-Host "  [web lint] No stylelint or eslint findings ($($cssFiles.Count) .css, $($jsFiles.Count) .js)." -ForegroundColor Green
    }
}

# dotnet ef migrations add always writes its output files with a UTF-8 BOM, which fails the repo's
# `charset = utf-8` format gate (.editorconfig) on the plain migration file — 137 of 137 authors have
# stripped it by hand (FlowOS#3435). This wrapper generates the migration through the module's own
# design-time factory (every module Infrastructure project has one — no --startup-project needed) and
# then strips the BOM from every file the command just wrote.
function Invoke-Migration {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Module,
        [Parameter(Mandatory = $true)]
        [string]$MigrationName
    )

    $moduleDir = Join-Path $repoRoot "src/Modules/$Module/FlowOS.Modules.$Module.Infrastructure"
    $csproj = Join-Path $moduleDir "FlowOS.Modules.$Module.Infrastructure.csproj"
    if (-not (Test-Path -LiteralPath $csproj)) {
        throw "No infrastructure project found for module '$Module' at $csproj. Pass -Module with the exact module folder name (e.g. Payments, LearningPaths)."
    }

    Invoke-Step -Name "EF migration: $MigrationName ($Module)" -Action {
        & dotnet ef migrations add $MigrationName --project $csproj
        if ($LASTEXITCODE -ne 0) {
            throw "dotnet ef migrations add failed."
        }
    }

    Invoke-Step -Name "Strip UTF-8 BOM from generated migration files" -Action {
        $migrationsDir = Join-Path $moduleDir "Persistence/Migrations"
        if (-not (Test-Path -LiteralPath $migrationsDir)) {
            $migrationsDir = Join-Path $moduleDir "Migrations"
        }

        $targets = @(Get-ChildItem -Path $migrationsDir -Filter "*_$MigrationName.cs" -ErrorAction SilentlyContinue) `
            + @(Get-ChildItem -Path $migrationsDir -Filter "*_$MigrationName.Designer.cs" -ErrorAction SilentlyContinue) `
            + @(Get-ChildItem -Path $migrationsDir -Filter "*ModelSnapshot.cs" -ErrorAction SilentlyContinue)

        foreach ($f in $targets) {
            $bytes = [System.IO.File]::ReadAllBytes($f.FullName)
            if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) {
                [System.IO.File]::WriteAllBytes($f.FullName, $bytes[3..($bytes.Length - 1)])
                Write-Host "  Stripped BOM: $($f.Name)" -ForegroundColor DarkGray
            }
        }
    }
}

# Mutation testing of one module's domain tests (#8982). Advisory: it is not part of fast/ci and nothing
# gates on it. Stryker rewrites the domain code one mutant at a time and re-runs tests/Unit/<Module>.Domain,
# so a surviving mutant is a line the tests do not pin. Attendance measured 88.9 % in 1m12s on this host.
function Invoke-Mutation {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Module
    )

    $domainCsproj = "FlowOS.Modules.$Module.Domain.csproj"
    $testDir = Join-Path $repoRoot "tests/Unit/FlowOS.Tests.Unit.$Module.Domain"
    if (-not (Test-Path -LiteralPath (Join-Path $testDir "FlowOS.Tests.Unit.$Module.Domain.csproj"))) {
        throw "No domain unit-test project found for module '$Module' in $testDir. Pass -Module with the exact module folder name (e.g. Attendance)."
    }

    $outputDir = Join-Path $repoRoot "artifacts/mutation/$Module"
    Invoke-Step -Name "Stryker.NET: $Module domain" -Action {
        & dotnet tool restore
        if ($LASTEXITCODE -ne 0) {
            throw "dotnet tool restore failed."
        }

        Push-Location $testDir
        try {
            & dotnet tool run dotnet-stryker --project $domainCsproj --reporter json --reporter html --output $outputDir
            if ($LASTEXITCODE -ne 0) {
                throw "Stryker.NET failed."
            }
        }
        finally {
            Pop-Location
        }
    }
}

# SCA (software composition analysis) — the vulnerable-dependency scan, run locally.
#
# This is the SAME command CI's `audit` step runs (flowos-ops#1280, FlowOS#4209), deliberately, so a
# local green and a CI green mean the same thing. It was `dotnet list package --vulnerable
# --include-transitive`, and that was replaced on measurement: it exits 0 while reporting findings, takes
# ~2 minutes against this solution, and does not honour `NuGetAuditSuppress` — so it reported the one
# advisory this repo has deliberately and reviewably suppressed (#3057) and a local run disagreed with CI.
#
# `--force` because a replayed restore answers from the assets file written when the tree last changed,
# and an advisory is published without anyone touching the tree. The four codes rather than
# `-warnaserror` so this enforces the audit and not NU1608/NU1701 version-conflict noise.
#
# Still non-blocking by default per repo convention (FLOWOS_HOOK_SECURITY=1 to fail) — the blocking
# verdict is CI's `audit` step, not this. To see advisories that ARE suppressed, which this cannot show
# by design, run `dotnet list package --vulnerable --include-transitive` by hand.
function Invoke-Security {
    param([switch]$Enforce)
    Invoke-Step -Name "Security scan (vulnerable NuGet packages)" -Action {
        $output = & dotnet restore $solutionPath --force -p:WarningsAsErrors=NU1901%3BNU1902%3BNU1903%3BNU1904 2>&1
        $exit = $LASTEXITCODE
        $output | Where-Object { $_ -match "NU19|error|warning" } | ForEach-Object { Write-Host $_ }
        if ($exit -ne 0) {
            if ($Enforce -or $env:FLOWOS_HOOK_SECURITY -eq "1") {
                throw "Vulnerable packages detected (see above)."
            }
            Write-Host "  [security] Vulnerable packages detected — non-blocking here; the CI audit step blocks (set FLOWOS_HOOK_SECURITY=1 to enforce locally)." -ForegroundColor Yellow
        }
        else {
            Write-Host "  [security] No vulnerable packages." -ForegroundColor Green
        }
    }
}


# FlowOS#4918 — the pipeline's `secrets` step, ported verbatim so a GitHub Actions run of `ci` and a
# build-node run of the pipeline scan THE SAME BYTES. The daemon's SecretScanTool.GitleaksCommand is
# the source; only the shell is different.
#
# THE `git archive HEAD` IS THE LOAD-BEARING PART, not a tidiness choice. gitleaks is pointed at an
# extracted copy of the COMMIT, never at the working tree — so the step's result cannot depend on
# where it sits in the stage order. That matters here specifically: `ci` runs this AFTER `build`, so a
# naive `--source .` would rescan freshly written bin/obj. Measured on a reused CI worktree (1.2 GB,
# 181 bin/obj directories): 13 findings against 3 on a clean tree, 12 of them the bundled Playwright
# JS under tests/UI/**/bin/Release/**/.playwright/** matching flowos-connection-string-password. An
# allowlist tuned on a clean tree silences about a thirteenth of what a dirty one reports, so the fix
# is to not look at build output at all.
#
# A repository with no .gitleaks.toml is SKIPPED deliberately (opt-in per repo, same shape as
# .hadolint.yaml) — flowos-ops has none, FlowOS does. Scanning full history is a separate decision
# that must be stated rather than assumed, and this does not make it.
function Invoke-SecretScan {
    Invoke-Step -Name "Secret scan (gitleaks, committed tree)" -Action {
        $config = Join-Path $repoRoot ".gitleaks.toml"
        if (-not (Test-Path -LiteralPath $config)) {
            Write-Host "  [secrets] skipped — no .gitleaks.toml (opt in per repo)." -ForegroundColor DarkGray
            return
        }

        $exeSuffix = if ($IsWindows) { ".exe" } else { "" }
        $gitleaks = Join-Path $repoRoot ".flowos-tooling/bin/gitleaks$exeSuffix"
        if (-not (Test-Path -LiteralPath $gitleaks)) {
            $found = Get-Command "gitleaks$exeSuffix" -ErrorAction SilentlyContinue
            if (-not $found) { $found = Get-Command "gitleaks" -ErrorAction SilentlyContinue }
            if ($found) { $gitleaks = $found.Source } else { Install-Gitleaks; $gitleaks = Join-Path $repoRoot ".flowos-tooling/bin/gitleaks$exeSuffix" }
        }
        if (-not (Test-Path -LiteralPath $gitleaks)) {
            throw "gitleaks not found and could not be installed — the secret scan cannot be skipped silently."
        }

        $work = Join-Path ([System.IO.Path]::GetTempPath()) ("flowos-secrets-" + [Guid]::NewGuid().ToString("N"))
        New-Item -ItemType Directory -Path $work -Force | Out-Null
        try {
            # Written to a file rather than piped: a PowerShell pipeline re-encodes the tar stream and
            # corrupts the archive on Windows, which would surface as a tar error, not as a scan result.
            $archive = Join-Path $work "head.tar"
            & git -C $repoRoot archive --format=tar -o $archive HEAD
            if ($LASTEXITCODE -ne 0) { throw "git archive HEAD failed — cannot scan the committed tree." }

            $tree = Join-Path $work "tree"
            New-Item -ItemType Directory -Path $tree -Force | Out-Null
            & tar -x -f $archive -C $tree
            if ($LASTEXITCODE -ne 0) { throw "Extracting the committed tree failed — cannot scan it." }

            # gitleaks --no-git prints no count, so «no leaks found» reads the same whether it walked the tree or nothing (#11311): count what was handed to it, and an empty tree is no scan.
            $scanned = @(Get-ChildItem -LiteralPath $tree -Recurse -File -Force).Count
            if ($scanned -eq 0) {
                Write-StepCount -Checked 0 -Failed $null -Note "the extracted tree is empty"
                throw "The committed tree extracted to no files — nothing was scanned, which is no result and not a clean one."
            }

            & $gitleaks detect --no-git --source $tree -c $config --redact --no-banner --exit-code 1
            if ($LASTEXITCODE -ne 0) {
                Write-StepCount -Checked $scanned -Failed $null -Note "gitleaks matched"
                throw "Secret scan FAILED — gitleaks matched sensitive data in the committed tree (see the finding above). Remove the secret, or add a scoped allowlist entry to .gitleaks.toml if it is a false positive."
            }
            Write-StepCount -Checked $scanned -Failed 0
            Write-Host "  [secrets] No leaks in the committed tree ($scanned files read)." -ForegroundColor Green
        }
        finally {
            Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
}

# #11157 — the secret scan of the WHOLE history, not of the tree a pull request carries. `Invoke-SecretScan` above reads
# `git archive HEAD`; what becomes public with the repository (#1080) is every commit, and past commits still carry what HEAD
# no longer does (#4183). Report-only against a baseline of the findings already known: a finding whose fingerprint is not in
# `.gitleaks-history-baseline.txt` fails the run, and the remaining baseline count is what shows the burn-down.
#
# The baseline is a list of fingerprints and NOT a gitleaks report on purpose. gitleaks' own `--baseline-path` compares every
# field of a finding, author, e-mail and commit message included, so a usable baseline file would put those into a public
# repository; a fingerprint is `commit:file:rule:line`, which the history already says. The comparison is therefore done here.
# Nothing printed or written ever carries the matched text: gitleaks runs with --redact and only rule, file, line and commit are kept.
# `FLOWOS_HISTORY_BASELINE_WRITE=1` rewrites the baseline from the current findings (a deliberate act, reviewed as a diff).
function Invoke-HistorySecretScan {
    Invoke-Step -Name "Secret scan (gitleaks, full git history)" -Action {
        $config = Join-Path $repoRoot ".gitleaks.toml"
        if (-not (Test-Path -LiteralPath $config)) { throw "No .gitleaks.toml — the history scan has no rules to apply." }

        $exeSuffix = if ($IsWindows) { ".exe" } else { "" }
        $gitleaks = Join-Path $repoRoot ".flowos-tooling/bin/gitleaks$exeSuffix"
        if (-not (Test-Path -LiteralPath $gitleaks)) {
            $found = Get-Command "gitleaks$exeSuffix" -ErrorAction SilentlyContinue
            if (-not $found) { $found = Get-Command "gitleaks" -ErrorAction SilentlyContinue }
            if ($found) { $gitleaks = $found.Source } else { Install-Gitleaks; $gitleaks = Join-Path $repoRoot ".flowos-tooling/bin/gitleaks$exeSuffix" }
        }
        if (-not (Test-Path -LiteralPath $gitleaks)) { throw "gitleaks not found and could not be installed — the history scan cannot be skipped silently." }

        # A shallow clone scans only the commits it has and would report a clean history: say so instead.
        if ((& git -C $repoRoot rev-parse --is-shallow-repository).Trim() -eq "true") {
            throw "This checkout is shallow — a scan of it is not a scan of the history. Fetch full history (actions/checkout fetch-depth: 0)."
        }

        $work = Join-Path ([System.IO.Path]::GetTempPath()) ("flowos-history-secrets-" + [Guid]::NewGuid().ToString("N"))
        New-Item -ItemType Directory -Path $work -Force | Out-Null
        try {
            $report = Join-Path $work "report.json"
            & $gitleaks detect --source $repoRoot -c $config --redact --no-banner --report-format json --report-path $report --exit-code 0
            if ($LASTEXITCODE -ne 0) { throw "gitleaks failed to scan the history (exit $LASTEXITCODE) — that is no result, not a clean one." }
            if (-not (Test-Path -LiteralPath $report)) { throw "gitleaks wrote no report — the scan did not complete." }

            $findings = @(Get-Content -LiteralPath $report -Raw | ConvertFrom-Json)
            $baselinePath = Join-Path $repoRoot ".gitleaks-history-baseline.txt"

            if ($env:FLOWOS_HISTORY_BASELINE_WRITE -eq "1") {
                $header = @(
                    "# Known findings of the full-history secret scan (#11157): one gitleaks fingerprint (commit:file:rule:line) per line.",
                    "# Written by FLOWOS_HISTORY_BASELINE_WRITE=1 ./dev.ps1 history-secrets. A line leaves this file only when its commit leaves the history (#4183)."
                )
                Set-Content -LiteralPath $baselinePath -Value ($header + @($findings | ForEach-Object { $_.Fingerprint } | Sort-Object -Unique)) -Encoding utf8NoBOM
                Write-Host "  [history-secrets] baseline rewritten: $(@($findings).Count) fingerprint(s) in $baselinePath" -ForegroundColor Yellow
            }

            $baseline = @()
            if (Test-Path -LiteralPath $baselinePath) {
                $baseline = @(Get-Content -LiteralPath $baselinePath | Where-Object { $_ -and -not $_.StartsWith("#") })
            }
            $known = [System.Collections.Generic.HashSet[string]]::new([string[]]$baseline)
            $seen = [System.Collections.Generic.HashSet[string]]::new([string[]]@($findings | ForEach-Object { $_.Fingerprint }))

            $new = @($findings | Where-Object { -not $known.Contains($_.Fingerprint) })
            $remaining = @($baseline | Where-Object { $seen.Contains($_) }).Count
            $gone = @($baseline | Where-Object { -not $seen.Contains($_) }).Count

            $commitsScanned = [int](& git -C $repoRoot rev-list --count --all)
            Write-StepCount -Checked $commitsScanned -Failed $new.Count -Note "commits"
            if ($commitsScanned -eq 0) { throw "The history has no commits to scan — that is no result, not a clean one." }

            $summaryDir = Join-Path $repoRoot "artifacts"
            New-Item -ItemType Directory -Path $summaryDir -Force | Out-Null
            [ordered]@{
                generatedAt       = [datetime]::UtcNow.ToString("o")
                commitsScanned    = $commitsScanned
                baselineRemaining = $remaining
                baselineGone      = $gone
                newFindings       = @($new | ForEach-Object { [ordered]@{ rule = $_.RuleID; file = $_.File; line = $_.StartLine; commit = $_.Commit } })
            } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $summaryDir "history-secrets.json") -Encoding utf8NoBOM

            $line = "history secret scan: $commitsScanned commit(s) read, $remaining known finding(s) remain in the baseline ($gone gone from history), $($new.Count) new"
            Write-Host "  [history-secrets] $line" -ForegroundColor $(if ($new.Count -gt 0) { "Red" } else { "Green" })
            if ($env:GITHUB_STEP_SUMMARY) {
                Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Value "**$line**"
                foreach ($f in $new) { Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Value "- NEW ``$($f.RuleID)`` in ``$($f.File):$($f.StartLine)`` at ``$($f.Commit.Substring(0, 9))``" }
            }

            if ($new.Count -gt 0) {
                foreach ($f in $new) { Write-Host "  NEW  $($f.RuleID)  $($f.File):$($f.StartLine)  commit $($f.Commit.Substring(0, 9))" -ForegroundColor Red }
                throw "History secret scan FAILED — $($new.Count) finding(s) outside the baseline (rule, file, line and commit above; the value is never printed). Remove the secret from the history, or, for a documented placeholder, scope an allowlist entry in .gitleaks.toml."
            }
        }
        finally {
            Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
}

$script:containerRuntimeResolution = $null

# flowos-ops#531: `podman info` succeeds via libpod without DOCKER_HOST or a reachable
# docker-compat socket at all — it proves the CLI works, not that Testcontainers (which needs
# that socket) can connect. FlowOS#3434: the reverse also lies — a socket that answers _ping is
# still invisible to Testcontainers unless DOCKER_HOST names it, so the probe passed, the suites
# ran, and 76 fixture constructors threw "Docker is either not running or misconfigured".
# So resolving the endpoint and EXPORTING it are one operation: whoever asks "is it available?"
# gets an answer that is true for the process that will actually open the container.
function Get-ContainerRuntime {
    param([switch]$Refresh, [switch]$NoAutoStart)

    if ($Refresh -or -not $script:containerRuntimeResolution) {
        $script:containerRuntimeResolution = Resolve-ContainerEndpoint -NoAutoStart:$NoAutoStart
        if ($script:containerRuntimeResolution.Reachable) {
            $applied = Initialize-ContainerRuntimeEnv -Resolution $script:containerRuntimeResolution
            if ($applied) {
                Write-Host "  [container runtime] $($applied -join '  ')" -ForegroundColor DarkGray
            }
        }
    }

    return $script:containerRuntimeResolution
}

function Invoke-Test {
    param(
        [switch]$NoBuild,
        [switch]$CollectCoverage,
        [switch]$SkipContainerSuites
    )

    # Every run writes TRX (one file per test assembly): the counts in the step table and the slowest
    # assemblies are read from them (flowos-ops#2537, F1). Coverage runs already did, into their own
    # directory; the others now write to artifacts/test-results.
    $trxDirectory = if ($CollectCoverage) { $coverageResultsDir } else { Join-Path "artifacts" "test-results" }
    if (-not (Test-Path -LiteralPath $trxDirectory)) {
        New-Item -ItemType Directory -Path $trxDirectory -Force | Out-Null
    }

    $coverageArgs = @("--logger:trx", "--results-directory", $trxDirectory)
    if ($CollectCoverage) {
        $coverageArgs = @("--collect:XPlat Code Coverage") + $coverageArgs
    }

    $noBuildArg = if ($NoBuild) { @("--no-build") } else { @() }
    $stepName = if ($CollectCoverage) { "Test+Coverage ($Configuration)" } else { "Test ($Configuration)" }

    $runtime = if ($SkipContainerSuites) { $null } else { Get-ContainerRuntime }
    $testFilter = if ($SkipContainerSuites) {
        Write-Host "  [integration suites SKIPPED by change scope 'light'] only documentation and process files changed (scripts/tooling/ci-scope.ps1); no integration test reads those (LightCiScopeSkippedSuitesDoNotReadDocumentationTests)." -ForegroundColor Yellow
        Write-SkippedStep -Name "Integration test suites (FlowOS.Tests.Integration.*)" -Reason "change scope light"
        "Category!=RequiresContainer&Category!=RequiresDocker&Category!=RequiresE2E&FullyQualifiedName!~FlowOS.Tests.Integration."
    } elseif ($runtime.Reachable) {
        $how = if ($runtime.AutoStarted) { "$($runtime.Source), started for this run" } else { $runtime.Source }
        Write-Host "  [container suites INCLUDED] endpoint $($runtime.Endpoint) ($how)" -ForegroundColor DarkGray
        "Category!=RequiresDocker&Category!=RequiresE2E"
    } else {
        Write-Host "  [container suites SKIPPED] no container runtime endpoint — $($runtime.Detail). Start one (see below) and re-run; './dev.ps1 integration' runs them explicitly." -ForegroundColor Yellow
        Write-Host "  [container suites SKIPPED] $(Get-ContainerRuntimeStartHint)" -ForegroundColor Yellow
        "Category!=RequiresContainer&Category!=RequiresDocker&Category!=RequiresE2E"
    }

    Invoke-Step -Name $stepName -Action {
        $dotnetArgs = @("test", $solutionPath, "-c", $Configuration, "--nologo", "-v", "minimal",
                        "--filter", $testFilter) + $noBuildArg + $coverageArgs

        # Only this run's TRX may be counted: stale files from an earlier run would add tests that did
        # not run now.
        Get-ChildItem -LiteralPath $trxDirectory -Filter "*.trx" -File -ErrorAction SilentlyContinue | Remove-Item -Force

        try {
            $result = Invoke-DotNetCaptured -Arguments $dotnetArgs
            if ($result.ExitCode -eq 0) { return }

            # ONE retry, and only for a crash that reached no verdict (flowos-ops#1645). Anything else —
            # a real failure, a build error, a filter that matched nothing — falls straight through, so
            # this cannot turn a red suite green by re-rolling it.
            if (-not (Test-RunnerCrashWithoutVerdict -Output $result.Output)) {
                throw "dotnet command failed: dotnet $($dotnetArgs -join ' ')"
            }

            Write-Host "  [test] the runner crashed in teardown after the tests finished — no verdict was reached (flowos-ops#862). Retrying once." -ForegroundColor Yellow
            # The crashed run's files describe the same assemblies the retry is about to run again.
            Get-ChildItem -LiteralPath $trxDirectory -Filter "*.trx" -File -ErrorAction SilentlyContinue | Remove-Item -Force
            $retry = Invoke-DotNetCaptured -Arguments $dotnetArgs
            if ($retry.ExitCode -ne 0) {
                throw "dotnet command failed after a runner-crash retry: dotnet $($dotnetArgs -join ' ')"
            }
        }
        finally {
            Write-TrxReport -Directory $trxDirectory
        }
    }
}

function Invoke-ContainerTest {
    param(
        [switch]$NoBuild,
        [switch]$CollectCoverage
    )

    # './dev.ps1 integration' is an explicit request for the container suites, so an unreachable
    # endpoint stops the stage with one sentence instead of handing the suites a socket they
    # cannot open and calling the resulting fixture crashes test failures (FlowOS#3434).
    Invoke-Step -Name "Container runtime check" -Action {
        $runtime = Get-ContainerRuntime
        if (-not $runtime.Reachable) {
            throw "No container runtime endpoint is reachable, so the container-backed suites cannot run — $($runtime.Detail). $(Get-ContainerRuntimeStartHint)"
        }
        $how = if ($runtime.AutoStarted) { "$($runtime.Source), started for this run" } else { $runtime.Source }
        Write-Host "  Endpoint: $($runtime.Endpoint) ($how)" -ForegroundColor DarkGray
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

# #11149 — the one number the nightly run exists to produce, read off the Cobertura file reportgenerator merged
# from every test run of the stage. Unlike Invoke-CoverageReport (which skips with a yellow line when the tool or
# the XML is missing, right for a developer's laptop), this THROWS: a night that measured nothing must report
# `failed`, never a green with no figure, and no threshold is applied to the number (policy: trend first).
function Invoke-CoverageFigure {
    Invoke-Step -Name "Coverage figure (ci-summary)" -Action {
        $cobertura = Join-Path $coverageReportDir "Cobertura.xml"
        if (-not (Test-Path -LiteralPath $cobertura)) {
            throw "No merged coverage report at $cobertura — the coverage step did not run (reportgenerator missing, or no test produced coverage), so there is no figure to report."
        }

        $root = ([xml](Get-Content -LiteralPath $cobertura -Raw)).coverage
        $line = [double]::Parse($root.'line-rate', [System.Globalization.CultureInfo]::InvariantCulture) * 100
        if ($line -le 0) {
            throw "The merged coverage report says $line % line coverage — a report that counted nothing is not a measurement."
        }

        $figure = [ordered]@{ line = [math]::Round($line, 2) }
        $branchRaw = $root.'branch-rate'
        if ($branchRaw) {
            $branch = [double]::Parse($branchRaw, [System.Globalization.CultureInfo]::InvariantCulture) * 100
            if ($branch -gt 0) { $figure.branch = [math]::Round($branch, 2) }
        }

        $script:CoverageFigure = $figure
        Write-Host "  line coverage $($figure.line) %$(if ($figure.Contains('branch')) { ", branch $($figure.branch) %" })" -ForegroundColor Green
    }
}

# Resolve a local flowos-ops checkout: FLOWOS_OPS_PATH env override, else a sibling directory of
# this repo. Shared by Invoke-Tool (packs the flowos CLI from source) and the demo-* stages
# (flowos-ops#909 moved compose.demo.yaml's canonical home into flowos-ops/deploy/flowos/demo/).
function Resolve-OpsPath {
    $candidate = if ($env:FLOWOS_OPS_PATH) { $env:FLOWOS_OPS_PATH } else { Join-Path $PSScriptRoot "../flowos-ops" }
    if (Test-Path $candidate) { return (Resolve-Path $candidate).Path }
    return $null
}

function Invoke-Tool {
    $packageId = "FlowOS.Ops.CLI"

    # Both of these route through the helper so they read and write the tool store that is on PATH,
    # not the repo-local one Initialize-Environment redirects DOTNET_CLI_HOME at (FlowOS#5088).
    $installed = Test-FlowOSCliToolInstalled -PackageId $packageId
    $toolPath = Get-FlowOSGlobalToolPath

    # Resolve the ops source: local checkout -> FLOWOS_CLI_SOURCE NuGet feed -> error.
    $opsPath = Resolve-OpsPath

    if ($opsPath) {
        $nugetOut = Join-Path $PSScriptRoot ".tools/nuget"
        $cliProj  = Join-Path $opsPath "src/FlowOS.Ops.CLI/FlowOS.Ops.CLI.csproj"

        # From the flowos-ops checkout, not this repo: the CLI targets .NET 11 and this repo's global.json
        # pins SDK 10.0.300, which cannot build it (NETSDK1045, flowos-ops#3032).
        Invoke-Step -Name "Pack flowos CLI from local source" -Action {
            Push-Location -LiteralPath $opsPath
            try {
                & dotnet pack $cliProj -c Release -o $nugetOut --no-build -v q
                if ($LASTEXITCODE -ne 0) {
                    & dotnet build $cliProj -c Release -v q
                    if ($LASTEXITCODE -ne 0) { throw "Build of FlowOS.Ops.CLI failed." }
                    & dotnet pack $cliProj -c Release -o $nugetOut --no-build -v q
                    if ($LASTEXITCODE -ne 0) { throw "Pack of FlowOS.Ops.CLI failed." }
                }
            }
            finally {
                Pop-Location
            }
        }

        $source = $nugetOut
    } elseif ($env:FLOWOS_CLI_SOURCE) {
        $source = $env:FLOWOS_CLI_SOURCE
    } else {
        throw "flowos-ops source not found. Set FLOWOS_OPS_PATH to the local flowos-ops checkout, or FLOWOS_CLI_SOURCE to a NuGet feed URL."
    }

    $operation = if ($installed) { "update" } else { "install" }
    $stepName = if ($installed) { "Update flowos CLI" } else { "Install flowos CLI" }

    Invoke-Step -Name $stepName -Action {
        Invoke-FlowOSGlobalTool -Arguments (Get-FlowOSCliToolCommand -Operation $operation -PackageId $packageId -Source $source) `
            -WorkingDirectory (Get-FlowOSCliToolWorkingDirectory -OpsPath $opsPath)
        if ($LASTEXITCODE -ne 0) { throw "dotnet tool $operation failed." }
    }

    Write-Host ""
    Write-Host "flowos CLI ready." -ForegroundColor Green
    # Named, not assumed: the defect this replaced wrote a second CLI into a store nothing puts on
    # PATH and still printed this line (FlowOS#5088).
    Write-Host "  Tool store:               $toolPath" -ForegroundColor White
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
        if ((Get-ContainerRuntime -Refresh).Reachable) {
            Write-Host "  Podman socket ready." -ForegroundColor Green
            return $true
        }
    }
    return $false
}

function Assert-ContainerRuntimeReady {
    param([string]$Stage)
    if ((Get-ContainerRuntime -Refresh).Reachable) { return }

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

    throw "Container runtime is not running, so './dev.ps1 $Stage' cannot start the database container. $(Get-ContainerRuntimeStartHint)"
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

# flowos-ops#909: compose.demo.yaml's canonical home moved to flowos-ops/deploy/flowos/demo/
# compose.yaml. Its build.context is ${FLOWOS_PRODUCT_DIR} (no longer "." — the file doesn't sit
# next to the Containerfile it builds anymore), so this repo's checkout root must be exported
# before podman-compose runs.
function Get-DemoComposeFile {
    $opsPath = Resolve-OpsPath
    if (-not $opsPath) {
        throw "flowos-ops checkout not found (needed for the demo compose file, flowos-ops#909). Set FLOWOS_OPS_PATH to the local flowos-ops checkout, or clone it as a sibling of this repo."
    }
    $composeFile = Join-Path $opsPath "deploy/flowos/demo/compose.yaml"
    if (-not (Test-Path $composeFile)) {
        throw "Demo compose file not found at $composeFile - is the flowos-ops checkout up to date?"
    }
    $env:FLOWOS_PRODUCT_DIR = $PSScriptRoot
    return $composeFile
}

function Invoke-DemoUp {
    Assert-ContainerRuntimeReady -Stage "demo-up"
    $composeFile = Get-DemoComposeFile
    Invoke-Step -Name "Start demo stack (podman-compose -f $composeFile up)" -Action {
        Invoke-ComposeUp -ComposeFile $composeFile
    }
}

function Invoke-DemoDown {
    $composeFile = Get-DemoComposeFile
    Invoke-Step -Name "Stop demo stack (podman-compose -f $composeFile down)" -Action {
        Invoke-ComposeDown -ComposeFile $composeFile
    }
}

function Invoke-DemoReset {
    Assert-ContainerRuntimeReady -Stage "demo-reset"
    $composeFile = Get-DemoComposeFile
    Invoke-Step -Name "Reset demo stack (down -v + up)" -Action {
        Invoke-ComposeDown -ComposeFile $composeFile -RemoveVolumes
        Invoke-ComposeUp -ComposeFile $composeFile
    }
}

# #11439 — the self-contained stack a runner brings up for the E2E suite and the ZAP scan: compose.yaml plus compose.e2e.yaml
# (the demo seed profile). podman-compose on a developer machine, the docker compose plugin on a GitHub runner (no podman there).
# #11452 — the e2e stack runs with the release flags STAGING runs. The boards, the help articles and the tests describe staging,
# while the stack's Development environment has every flag off; the help clip of «create a class» met the flat form because the
# five-step wizard is behind Release.Scheduling.EventWizard (on in staging). The flags are read from appsettings.Staging.json — one
# source, no second list to drift — and written as a compose override under .tmp/ (git-ignored). Only `true` values are carried.
function Write-E2EReleaseFlagsOverride {
    $source = Join-Path $repoRoot "src/Web/FlowOS.Web/appsettings.Staging.json"
    if (-not (Test-Path -LiteralPath $source)) { return $null }
    $text = (Get-Content -LiteralPath $source -Raw) -replace '(?m)^\s*//.*$', ''
    $release = ($text | ConvertFrom-Json).Release
    if ($null -eq $release) { return $null }
    $lines = @()
    foreach ($group in $release.PSObject.Properties) {
        if ($group.Value -isnot [pscustomobject]) { continue }
        foreach ($flag in $group.Value.PSObject.Properties) {
            if ($flag.Value -eq $true) { $lines += "      Release__$($group.Name)__$($flag.Name): ""true""" }
        }
    }
    if ($lines.Count -eq 0) { return $null }
    $dir = Join-Path $repoRoot ".tmp/flowos/e2e"
    New-Item -ItemType Directory -Path $dir -Force | Out-Null
    $path = Join-Path $dir "compose.release-flags.yaml"
    (@("services:", "  web:", "    environment:") + $lines) | Set-Content -LiteralPath $path -Encoding utf8
    Write-Host "  Release flags: $($lines.Count) from appsettings.Staging.json" -ForegroundColor DarkGray
    return $path
}

function Get-E2EStack {
    $command = $null
    $base = @()
    if (Get-Command "podman-compose" -ErrorAction SilentlyContinue) {
        $command = "podman-compose"
    }
    elseif (Get-Command "docker" -ErrorAction SilentlyContinue) {
        $command = "docker"
        $base = @("compose")
    }
    else {
        throw "Neither podman-compose nor docker compose is on PATH."
    }
    $files = $base + @("-f", "compose.yaml", "-f", "compose.e2e.yaml")
    $flags = Write-E2EReleaseFlagsOverride
    if ($flags) { $files += @("-f", $flags) }
    return @{ Command = $command; Files = $files; BaseUrl = "http://localhost:8080" }
}

function Invoke-E2EStackUp {
    param([hashtable]$Stack)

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
            throw "$runtime daemon is not running. Start it before running this stage."
        }
        Write-Host "  Runtime: $runtime" -ForegroundColor DarkGray
    }

    Invoke-Step -Name "Start app stack (compose)" -Action {
        # Podman/buildah read .containerignore; docker reads only .dockerignore. Without one, `COPY . .` of the image build pulls the
        # host's bin/ and obj/ in over the image's own restore (NETSDK1047: no linux-x64 target in the host's project.assets.json,
        # the first runner run of #11439), so docker gets the same exclusions from the one source file. The copy is generated and ignored by git.
        if ($Stack.Command -eq "docker" -and -not (Test-Path -LiteralPath ".dockerignore")) {
            Copy-Item -LiteralPath ".containerignore" -Destination ".dockerignore"
        }
        $files = $Stack.Files
        # #11466 (layer 3): when the workflow names the image main already built (`ghcr.io/…/flowos-web:<sha12>`, image.yml), the
        # stack runs THAT image — the one staging runs — instead of building the tree again; compose.yaml's `image:` reads
        # FLOWOS_IMAGE_TAG. Without it (a local run, a commit the image job skipped) the stack builds as before.
        $prebuilt = $env:FLOWOS_E2E_IMAGE
        if ($prebuilt) {
            Write-Host "  Image: $prebuilt (prebuilt, not built here)" -ForegroundColor DarkGray
            $env:FLOWOS_IMAGE_TAG = $prebuilt
            # The runtime pulls a single image; `podman-compose pull <image>` is not a thing, `podman pull` is.
            $puller = if ($Stack.Command -eq "podman-compose") { "podman" } else { $Stack.Command }
            & $puller pull $prebuilt
            if ($LASTEXITCODE -ne 0) {
                throw "pull of $prebuilt failed."
            }
            & $Stack.Command @files up -d --no-build
        }
        else {
            & $Stack.Command @files up -d --build
        }
        if ($LASTEXITCODE -ne 0) {
            throw "compose up failed."
        }

        $healthUrl = "$($Stack.BaseUrl)/health/ready"
        # The demo seed profile runs at boot (compose.e2e.yaml), so a cold runner needs longer than a warm laptop.
        $deadline = [datetime]::UtcNow.AddSeconds(300)
        Write-Host "  Waiting for $healthUrl ..." -ForegroundColor DarkGray
        $ready = $false
        while ([datetime]::UtcNow -lt $deadline) {
            try {
                $r = Invoke-WebRequest $healthUrl -UseBasicParsing -TimeoutSec 3 -ErrorAction Stop
                if ($r.StatusCode -lt 300) { $ready = $true; break }
            } catch {
                Write-Verbose "Health check not answering yet: $($_.Exception.Message)"
            }
            Start-Sleep -Seconds 3
        }
        if (-not $ready) {
            throw "App did not become healthy at $healthUrl within 300 seconds."
        }
        Write-Host "  App ready." -ForegroundColor Green

        # #11452 — SeedRunner catches a failed scenario, logs it at Error and carries on, so a stack whose demo seed half-failed
        # is "ready" and the suite then fails far from the cause (run 45618199183: every /admin/* page landed on the disciplines
        # gate). Name the failed scenarios here, where the cause is, and keep them beside the results.
        $bootLog = (& $Stack.Command @files logs --no-color web 2>&1) | Out-String
        $failedScenarios = @($bootLog -split "`n" |
            Where-Object { $_ -match "Seed scenario '\{Scenario\}' failed" -or $_ -match "Seed scenario '[^']+' failed" } |
            ForEach-Object { if ($_ -match '"Scenario":"([^"]+)"') { $Matches[1] } elseif ($_ -match "Seed scenario '([^']+)' failed") { $Matches[1] } } |
            Select-Object -Unique)
        if ($failedScenarios.Count -gt 0) {
            $resultsDir = Join-Path "artifacts" "e2e-results"
            if (-not (Test-Path -LiteralPath $resultsDir)) { New-Item -ItemType Directory -Path $resultsDir -Force | Out-Null }
            $failedScenarios | Set-Content -LiteralPath (Join-Path $resultsDir "seed-failures.txt")
            Write-Warning "Demo seed scenario(s) failed at boot — tests that need their data will fail for that reason: $($failedScenarios -join ', ')"
        }
    }
}

# The web log is written BEFORE the stack goes down: after `down` the container is gone and a stack that never came up
# would leave an empty log exactly when it is needed.
function Invoke-E2EStackDown {
    param([hashtable]$Stack, [switch]$Failed)

    Invoke-Step -Name "Stop app stack (compose)" -Action {
        $files = $Stack.Files
        if ($Failed) {
            if (-not (Test-Path -LiteralPath "artifacts")) { New-Item -ItemType Directory -Path "artifacts" -Force | Out-Null }
            & $Stack.Command @files logs --no-color web *> (Join-Path "artifacts" "e2e-web.log")
        }
        & $Stack.Command @files down
    }
}

function Invoke-E2ETest {
    param([switch]$NoBuild)

    $e2eProject = Join-Path $repoRoot "tests\UI\FlowOS.UI.E2E.Tests\FlowOS.UI.E2E.Tests.csproj"
    $stack = Get-E2EStack

    $testError = $null
    try {
        Invoke-E2EStackUp -Stack $stack

        $env:FLOWOS_E2E_BASE_URL = $stack.BaseUrl
        # The studio host of the demo seed (credentials.md: a throwaway local account written by DemoStudiosWithScheduleScenario).
        # Left alone when the caller already set them, so a developer can point the suite at another person.
        if (-not $env:FLOWOS_E2E_EMAIL) { $env:FLOWOS_E2E_EMAIL = "flow.kyiv@demo.flowos.ua" }
        if (-not $env:FLOWOS_E2E_PASSWORD) { $env:FLOWOS_E2E_PASSWORD = "Demo!Studio#2026" }

        $e2eResults = Join-Path "artifacts" "e2e-results"
        if (-not (Test-Path -LiteralPath $e2eResults)) { New-Item -ItemType Directory -Path $e2eResults -Force | Out-Null }
        Get-ChildItem -LiteralPath $e2eResults -Filter "*.trx" -File -ErrorAction SilentlyContinue | Remove-Item -Force

        $dotnetArgs = @("test", $e2eProject, "-c", $Configuration, "--nologo", "-v", "normal",
                        # The help capture (HelpArticleCaptureTests) is its own run against a stand (docs/help/README.md): it photographs every step of every
                        # article in four variants and reports nothing until the end, so inside this suite it ran past the hang timeout and every run
                        # ended aborted (#11452, read from the hang dumps of runs 45687848894, 45690306629, 45694986129).
                        "--filter", "Category=RequiresE2E&FullyQualifiedName!~HelpArticleCaptureTests", "--logger:trx", "--results-directory", $e2eResults,
                        # A test that hangs holds the whole run (#11452: the first full run was cancelled by hand after 27 minutes among failing
                        # tests). The host is killed after five minutes without progress (the first complete run printed nothing for six minutes after its ninth failure, then was cancelled by hand) and the run fails with the hung test named.
                        "--blame-hang-timeout", "5m")
        if ($NoBuild) { $dotnetArgs += "--no-build" }

        Invoke-Step -Name "E2E Tests ($Configuration)" -Action {
            & dotnet @dotnetArgs
            $exit = $LASTEXITCODE
            Write-TrxReport -Directory $e2eResults
            if ($exit -ne 0) { throw "E2E tests failed." }
            # The suite SKIPS what it cannot run (#3390), and a skip is not a failure to xUnit: a run that executed nothing
            # must say so instead of reading as green.
            if ($null -eq $script:LastTrxSummary -or $script:LastTrxSummary.Executed -le 0) {
                throw "No E2E test executed - every one was skipped or none was found, so this run proved nothing."
            }
        }
    } catch {
        $testError = $_
    } finally {
        Invoke-E2EStackDown -Stack $stack -Failed:($null -ne $testError)
    }

    if ($null -ne $testError) { throw $testError }
}

# #11439 — the ZAP baseline scan of the same self-contained stack. dast.ps1 is the one scanner script (the staging DAST of
# #9892 runs it too); -Scanners zap leaves Nuclei and testssl out, and a run with no report is exit 4, which fails the step.
function Invoke-DastScan {
    $stack = Get-E2EStack
    $dastScript = Join-Path $repoRoot "scripts/security/dast.ps1"
    $outDir = Join-Path $repoRoot "artifacts/dast"
    # The scanner containers run on the runtime the stack runs on: docker on a runner, podman on a developer machine.
    $scanRuntime = if ($stack.Command -eq "docker") { "docker" } else { "podman" }

    $scanError = $null
    try {
        Invoke-E2EStackUp -Stack $stack

        Invoke-Step -Name "ZAP baseline scan" -Action {
            & pwsh -NoProfile -File $dastScript -BaseUrl $stack.BaseUrl -Mode passive -Runtime $scanRuntime -Scanners zap -OutDir $outDir
            if ($LASTEXITCODE -ne 0) { throw "dast.ps1 exited $LASTEXITCODE (1 = a confirmed High finding, 4 = no report: a scan that produced nothing is not clean)." }
        }
    } catch {
        $scanError = $_
    } finally {
        Invoke-E2EStackDown -Stack $stack -Failed:($null -ne $scanError)
    }

    if ($null -ne $scanError) { throw $scanError }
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

# The PowerShell `ci` runs on (#12826): .github/workflows/ci.yml reads both and puts this pwsh first on PATH.
$script:powershellVersion = "7.6.9"
$script:powershellSha256 = "1da6d6d6035d651f20e70ddee7c4c15ac6ab8b9fb40ee92240d91263f28a884b"
$gitleaksVersion = "8.18.4"

# FlowOS#12611 (A). The release's own gitleaks_8.18.4_checksums.txt, read 2026-12-11; the downloaded archive is checked against it before
# it is extracted, here and in the CI workflow, which reads this table. Platforms not listed install unverified, as before.
$gitleaksSha256 = @{
    "linux_x64"   = "ba6dbb656933921c775ee5a2d1c13a91046e7952e9d919f9bac4cec61d628e7d"
    "linux_arm64" = "bf5f7f466ebfade1296c8bd32cf7d3f592c2aa78836aa9980ffbe2cadca7a861"
}

function Install-Gitleaks {
    # Gitleaks is the tool's proper product name, not a plural common noun.
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseSingularNouns', '', Justification = 'Gitleaks is the tool name, not a plural noun.')]
    param()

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

    $expected = $gitleaksSha256["${os}_${arch}"]
    if ($expected) {
        $actual = (Get-FileHash -LiteralPath $tmp -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actual -ne $expected) {
            Remove-Item -Force $tmp -ErrorAction SilentlyContinue
            Write-Host "  gitleaks archive checksum mismatch (expected $expected, got $actual) — not installed." -ForegroundColor Yellow
            return
        }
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

$shellcheckVersion = "0.11.0"

# Standalone binary, same shape as Install-Gitleaks above — no package manager, no sudo. Verified
# working sudo-free path for FlowOS#5087 (a fresh agent host has no shellcheck and `ci` blocks on it
# unconditionally — see the Invoke-ShellLint comment above).
function Install-ShellCheck {
    $binDir = Join-Path $repoRoot ".flowos-tooling/bin"
    $exe = if ($IsWindows) { "shellcheck.exe" } else { "shellcheck" }
    $target = Join-Path $binDir $exe

    if (Test-Path -LiteralPath $target) {
        $versionLine = (& $target --version 2>$null) | Select-String "^version:"
        if ($versionLine -and $versionLine.ToString().Substring(8).Trim() -eq $shellcheckVersion) {
            Write-Host "  shellcheck $shellcheckVersion already installed at: $target" -ForegroundColor DarkGray
            return
        }
    }

    if ($IsWindows) {
        $asset = "shellcheck-v${shellcheckVersion}.zip"
    }
    else {
        $os = if ($IsMacOS) { "darwin" } else { "linux" }
        $arch = switch ([System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture) {
            "Arm64" { "aarch64" }
            default { "x86_64" }
        }
        $asset = "shellcheck-v${shellcheckVersion}.${os}.${arch}.tar.xz"
    }
    $url = "https://github.com/koalaman/shellcheck/releases/download/v${shellcheckVersion}/$asset"

    New-Item -ItemType Directory -Force -Path $binDir | Out-Null
    $tmp = Join-Path ([System.IO.Path]::GetTempPath()) $asset
    Write-Host "  Downloading $url" -ForegroundColor DarkGray
    try {
        Invoke-WebRequest -Uri $url -OutFile $tmp -UseBasicParsing
    }
    catch {
        Write-Host "  Download failed: $($_.Exception.Message). Install shellcheck $shellcheckVersion manually into $binDir." -ForegroundColor Yellow
        return
    }

    $extractDir = Join-Path ([System.IO.Path]::GetTempPath()) "shellcheck-$shellcheckVersion-extract"
    if (Test-Path -LiteralPath $extractDir) { Remove-Item -Recurse -Force $extractDir }
    New-Item -ItemType Directory -Force -Path $extractDir | Out-Null
    if ($IsWindows) {
        Expand-Archive -Path $tmp -DestinationPath $extractDir -Force
        Copy-Item -Force (Join-Path $extractDir $exe) $target
    }
    else {
        & tar -xJf $tmp -C $extractDir
        if ($LASTEXITCODE -ne 0) {
            Write-Host "  Extraction failed for $tmp." -ForegroundColor Yellow
            return
        }
        Copy-Item -Force (Join-Path $extractDir "shellcheck-v$shellcheckVersion/shellcheck") $target
        & chmod +x $target
    }
    Remove-Item -Recurse -Force $extractDir -ErrorAction SilentlyContinue
    Remove-Item -Force $tmp -ErrorAction SilentlyContinue
    Write-Host "  shellcheck $shellcheckVersion installed at: $target" -ForegroundColor Green
}

# FlowOS#12611 (A). The CI workflow installs these two from their GitHub releases, checked against these digests, instead of from PyPI and
# the PowerShell Gallery (a Gallery answer of «No match was found» turned `ci` red on 2026-12-11). ruff's digests are the release's own
# `.sha256` files; PSScriptAnalyzer publishes none, so its digest is the one computed from the release asset on 2026-12-11. Local setup
# still installs ruff through pipx/uv and PSScriptAnalyzer from the Gallery.
$script:ruffVersion = "0.17.4"
$script:ruffSha256 = @{
    "x86_64-unknown-linux-gnu"  = "3ab2b34aeacdbc1ea5c529cdbda3e05792633d587228123fd09f3b5a0facb27a"
    "aarch64-unknown-linux-gnu" = "b939676db4532f748dc38c41361a29260f18b3e24a787d46d9278e449c25c2cf"
}
$script:psScriptAnalyzerVersion = "1.23.0"
$script:psScriptAnalyzerSha256 = "b9969345f78251112fb75bdddc789be8689a343472a2e09762303aa03287afab"

$shfmtVersion = "3.14.0"

# flowos-ops#2730 (C). The release publishes no checksum file, so these are the sha256 digests GitHub itself records for the two Linux
# assets (`gh api repos/mvdan/sh/releases/tags/v3.14.0`, asset `digest`, read 2026-11-21): an integrity check of the downloaded file against
# what the publisher uploaded — not an independent signature. Other platforms download unverified, as before. The CI workflow reads
# both the version and these from this file, so there is one copy.
$shfmtSha256 = @{
    "linux_amd64" = "fe42021c7272ef2d67ea36cbc3031683c625d0badec733ef3a57b567246a0b66"
    "linux_arm64" = "8029959a945b5c6f2bc92ce53fca5cf0384c811cc0884b25b196a093a005657a"
}

# shfmt ships a bare per-platform binary (no archive), unlike shellcheck/gitleaks above.
function Install-Shfmt {
    $binDir = Join-Path $repoRoot ".flowos-tooling/bin"
    $exe = if ($IsWindows) { "shfmt.exe" } else { "shfmt" }
    $target = Join-Path $binDir $exe

    if (Test-Path -LiteralPath $target) {
        $existing = (& $target --version 2>$null)
        if ($existing -and $existing.Trim() -eq "v$shfmtVersion") {
            Write-Host "  shfmt v$shfmtVersion already installed at: $target" -ForegroundColor DarkGray
            return
        }
    }

    $os = if ($IsWindows) { "windows" } elseif ($IsMacOS) { "darwin" } else { "linux" }
    $arch = switch ([System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture) {
        "Arm64" { "arm64" }
        default { "amd64" }
    }
    $assetExt = if ($IsWindows) { ".exe" } else { "" }
    $asset = "shfmt_v${shfmtVersion}_${os}_${arch}${assetExt}"
    $url = "https://github.com/mvdan/sh/releases/download/v${shfmtVersion}/$asset"

    New-Item -ItemType Directory -Force -Path $binDir | Out-Null
    Write-Host "  Downloading $url" -ForegroundColor DarkGray
    try {
        Invoke-WebRequest -Uri $url -OutFile $target -UseBasicParsing
    }
    catch {
        Write-Host "  Download failed: $($_.Exception.Message). Install shfmt v$shfmtVersion manually into $binDir." -ForegroundColor Yellow
        return
    }
    $expected = $shfmtSha256["${os}_${arch}"]
    if ($expected) {
        $actual = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actual -ne $expected) {
            Remove-Item -LiteralPath $target -Force -ErrorAction SilentlyContinue
            throw "shfmt $asset does not match its pinned sha256 (expected $expected, got $actual) — the file was removed, not installed."
        }
    }
    if (-not $IsWindows) { & chmod +x $target }
    Write-Host "  shfmt v$shfmtVersion installed at: $target" -ForegroundColor Green
}

$uvVersion = "0.12.9"

# uv is a single static binary with no Python dependency of its own, so it bootstraps `uv tool
# install` on a host where pipx cannot even be installed sudo-free — a PEP 668 "externally managed"
# host with no python3-venv (measured on DESKTOP-1B0B89L, FlowOS#5087). Used below as the fallback
# yamllint/ruff installer when pipx is absent.
function Install-Uv {
    $binDir = Join-Path $repoRoot ".flowos-tooling/bin"
    $exe = if ($IsWindows) { "uv.exe" } else { "uv" }
    $target = Join-Path $binDir $exe

    if (Test-Path -LiteralPath $target) {
        $existing = (& $target --version 2>$null)
        if ($existing -and $existing.Trim().StartsWith("uv $uvVersion")) {
            Write-Host "  uv $uvVersion already installed at: $target" -ForegroundColor DarkGray
            return $target
        }
    }

    $os = if ($IsWindows) { "pc-windows-msvc" } elseif ($IsMacOS) { "apple-darwin" } else { "unknown-linux-gnu" }
    $arch = switch ([System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture) {
        "Arm64" { "aarch64" }
        default { "x86_64" }
    }
    $triple = "$arch-$os"
    $ext = if ($IsWindows) { "zip" } else { "tar.gz" }
    $asset = "uv-$triple.$ext"
    $url = "https://github.com/astral-sh/uv/releases/download/$uvVersion/$asset"

    New-Item -ItemType Directory -Force -Path $binDir | Out-Null
    $tmp = Join-Path ([System.IO.Path]::GetTempPath()) $asset
    Write-Host "  Downloading $url" -ForegroundColor DarkGray
    try {
        Invoke-WebRequest -Uri $url -OutFile $tmp -UseBasicParsing
    }
    catch {
        Write-Host "  Download failed: $($_.Exception.Message). Install uv $uvVersion manually into $binDir." -ForegroundColor Yellow
        return $null
    }

    $extractDir = Join-Path ([System.IO.Path]::GetTempPath()) "uv-$uvVersion-extract"
    if (Test-Path -LiteralPath $extractDir) { Remove-Item -Recurse -Force $extractDir }
    New-Item -ItemType Directory -Force -Path $extractDir | Out-Null
    if ($IsWindows) {
        Expand-Archive -Path $tmp -DestinationPath $extractDir -Force
    }
    else {
        & tar -xzf $tmp -C $extractDir
        if ($LASTEXITCODE -ne 0) {
            Write-Host "  Extraction failed for $tmp." -ForegroundColor Yellow
            return $null
        }
    }
    Copy-Item -Force (Join-Path $extractDir "uv-$triple/$exe") $target
    Remove-Item -Recurse -Force $extractDir -ErrorAction SilentlyContinue
    Remove-Item -Force $tmp -ErrorAction SilentlyContinue
    if (-not $IsWindows) { & chmod +x $target }
    Write-Host "  uv $uvVersion installed at: $target" -ForegroundColor Green
    return $target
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

    Invoke-Step -Name "Install stylelint + eslint (npm devDependencies)" -Action {
        # Pinned in package.json and resolved from node_modules, never from PATH — see the note on
        # Invoke-WebAssetLint for why a PATH lookup would lint with a different tool per machine.
        if (-not (Get-Command npm -ErrorAction SilentlyContinue)) {
            Write-Host "  npm not found — install Node.js 18+ (https://nodejs.org), then run: npm ci" -ForegroundColor Yellow
            return
        }

        # --prefix: without it this installs relative to the ambient cwd, so `./dev.ps1 setup` run from
        # outside the repo root reports GREEN having provisioned nothing, and the next `./dev.ps1 ci`
        # throws "stylelint/eslint not installed" with no clue why.
        & npm ci --prefix $repoRoot --no-audit --no-fund
        if ($LASTEXITCODE -ne 0) {
            Write-Host "  npm ci failed. Install manually: npm ci" -ForegroundColor Yellow
        }
        else {
            Write-Host "  stylelint and eslint installed into node_modules." -ForegroundColor Green
        }
    }

    Invoke-Step -Name "Install reportgenerator (global dotnet tool)" -Action {
        $rg = Get-Command "reportgenerator" -ErrorAction SilentlyContinue
        if ($rg) {
            Write-Host "  reportgenerator already installed at: $($rg.Source)" -ForegroundColor DarkGray
            return
        }

        # FlowOS#5088, same defect one tool over — MEASURED on DESKTOP-1B0B89L, where
        # .flowos-tooling/dotnet-cli-home/.dotnet/tools held reportgenerator and ~/.dotnet/tools did
        # not. A bare `--global` install runs under Initialize-Environment's DOTNET_CLI_HOME redirect
        # and lands off PATH, so the `Get-Command` above never finds it, `coverage` says "Run
        # './dev.ps1 setup' to install it", setup installs it into the same invisible store, and the
        # loop never terminates while every step reports success.
        Write-Host "  Installing dotnet-reportgenerator-globaltool..." -ForegroundColor DarkGray
        Invoke-FlowOSGlobalTool -Arguments @("tool", "install", "--global", "dotnet-reportgenerator-globaltool")
        if ($LASTEXITCODE -ne 0) {
            Write-Host "  Installation failed. Install manually: dotnet tool install --global dotnet-reportgenerator-globaltool" -ForegroundColor Yellow
        } else {
            Write-Host "  reportgenerator installed into $(Get-FlowOSGlobalToolPath)." -ForegroundColor Green
        }
    }

    Invoke-Step -Name "Install gitleaks (secret scanner for the pre-commit hook)" -Action {
        Install-Gitleaks
    }

    # FlowOS#5087: `ci`'s lint steps block unconditionally on PSScriptAnalyzer/shellcheck/shfmt, but
    # this script installed none of the three, so a machine that had just run `setup` still could not
    # run `ci` — every one of the four steps below either installs its tool sudo-free or throws,
    # rather than warning and reporting `setup` complete regardless (the yamllint/ruff steps used to
    # do exactly that, which is what let the gap through: a Yellow line is not "loud" if the process
    # still exits 0 having provisioned nothing).
    Invoke-Step -Name "Install PSScriptAnalyzer module (CurrentUser scope)" -Action {
        if (Get-Module -ListAvailable -Name PSScriptAnalyzer) {
            Write-Host "  PSScriptAnalyzer already installed." -ForegroundColor DarkGray
            return
        }

        # -Scope CurrentUser needs no sudo — same reasoning as pipx/uv below, just PowerShell's own
        # package manager instead of Python's.
        try {
            Install-Module PSScriptAnalyzer -Scope CurrentUser -Force -AllowClobber -ErrorAction Stop
        }
        catch {
            throw "Install-Module PSScriptAnalyzer failed: $($_.Exception.Message)"
        }

        if (-not (Get-Module -ListAvailable -Name PSScriptAnalyzer)) {
            throw "Install-Module PSScriptAnalyzer reported success but the module still cannot be found — check `$env:PSModulePath."
        }
        Write-Host "  PSScriptAnalyzer installed." -ForegroundColor Green
    }

    Invoke-Step -Name "Install shellcheck" -Action {
        if (Resolve-FlowOSTool -Name "shellcheck") {
            Write-Host "  shellcheck already installed." -ForegroundColor DarkGray
            return
        }
        Install-ShellCheck
        if (-not (Resolve-FlowOSTool -Name "shellcheck")) {
            throw "shellcheck could not be installed sudo-free (see the download failure above). Install manually: see https://github.com/koalaman/shellcheck#installing"
        }
    }

    Invoke-Step -Name "Install shfmt" -Action {
        if (Resolve-FlowOSTool -Name "shfmt") {
            Write-Host "  shfmt already installed." -ForegroundColor DarkGray
            return
        }
        Install-Shfmt
        if (-not (Resolve-FlowOSTool -Name "shfmt")) {
            throw "shfmt could not be installed sudo-free (see the download failure above). Install manually: see https://github.com/mvdan/sh#shfmt"
        }
    }

    # pipx over pip/apt (Zenbook, PR review #4246): a plain `pip install --user` fails outright on a
    # PEP 668 "externally managed" host (Debian 12+/Ubuntu 23.10+, which both flowos-dev-host and
    # zenbook are) unless the user passes --break-system-packages — not something a setup script
    # should silently do to system Python. pipx installs into its own isolated venv and exposes just
    # the `yamllint` binary on PATH, so it needs no such flag and cannot collide with any other
    # Python tool on the host. apt-get would work too but needs sudo, which this script never assumes.
    #
    # FlowOS#5087: pipx itself is not always installable sudo-free — a PEP 668 host with no
    # python3-venv can bootstrap neither `pip install --user pipx` nor `python3 -m venv` (measured on
    # DESKTOP-1B0B89L). uv is a single static binary with no such dependency, so it is the fallback
    # here, not a second first choice — a host where pipx already works keeps using it unchanged.
    Invoke-Step -Name "Install yamllint (pipx, falling back to uv)" -Action {
        if (Resolve-FlowOSTool -Name "yamllint") {
            Write-Host "  yamllint already installed." -ForegroundColor DarkGray
            return
        }

        if (Get-Command pipx -ErrorAction SilentlyContinue) {
            & pipx install yamllint
            if ($LASTEXITCODE -eq 0) {
                Write-Host "  yamllint installed (pipx)." -ForegroundColor Green
                return
            }
            Write-Host "  pipx install failed — falling back to uv." -ForegroundColor Yellow
        }

        $uv = Resolve-FlowOSTool -Name "uv"
        if (-not $uv) { $uv = Install-Uv }
        if (-not $uv) {
            throw "Neither pipx nor uv is available to install yamllint. Install manually: pipx install yamllint (or: sudo apt-get install -y yamllint / pip install yamllint)"
        }

        $toolBinDir = Join-Path $repoRoot ".flowos-tooling/bin"
        $env:UV_TOOL_BIN_DIR = $toolBinDir
        # --force: `uv tool install` is idempotent against uv's OWN tool registry
        # (~/.local/share/uv/tools), not against whether a shim exists at $env:UV_TOOL_BIN_DIR — a
        # tool already registered there from a run with a different UV_TOOL_BIN_DIR (or no override
        # at all) reports "already installed" and skips recreating the shim, leaving it unresolvable
        # from .flowos-tooling/bin (measured on DESKTOP-1B0B89L, FlowOS#5087 follow-up).
        & $uv tool install yamllint --quiet --force
        if ($LASTEXITCODE -ne 0 -or -not (Resolve-FlowOSTool -Name "yamllint")) {
            throw "uv tool install yamllint failed (see above)."
        }
        Write-Host "  yamllint installed (uv) into $toolBinDir." -ForegroundColor Green
    }

    # Same reasoning as yamllint above: pipx over a bare `pip install --user`, isolated venv,
    # exposes just the `ruff` binary on PATH — uv as the sudo-free fallback when pipx is unavailable.
    Invoke-Step -Name "Install ruff (pipx, falling back to uv)" -Action {
        if (Resolve-FlowOSTool -Name "ruff") {
            Write-Host "  ruff already installed." -ForegroundColor DarkGray
            return
        }

        if (Get-Command pipx -ErrorAction SilentlyContinue) {
            & pipx install ruff
            if ($LASTEXITCODE -eq 0) {
                Write-Host "  ruff installed (pipx)." -ForegroundColor Green
                return
            }
            Write-Host "  pipx install failed — falling back to uv." -ForegroundColor Yellow
        }

        $uv = Resolve-FlowOSTool -Name "uv"
        if (-not $uv) { $uv = Install-Uv }
        if (-not $uv) {
            throw "Neither pipx nor uv is available to install ruff. Install manually: pipx install ruff (or: pip install ruff)"
        }

        $toolBinDir = Join-Path $repoRoot ".flowos-tooling/bin"
        $env:UV_TOOL_BIN_DIR = $toolBinDir
        # --force: same reasoning as yamllint's install step above.
        & $uv tool install ruff --quiet --force
        if ($LASTEXITCODE -ne 0 -or -not (Resolve-FlowOSTool -Name "ruff")) {
            throw "uv tool install ruff failed (see above)."
        }
        Write-Host "  ruff installed (uv) into $toolBinDir." -ForegroundColor Green
    }
}

Confirm-Solution
Initialize-Environment

switch ($Stage) {
    "guards" {
        Invoke-FastGuardRun
    }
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
        # #11466 (layer 3): the E2E project references no project of the solution, so `dotnet test` builds just it; the app under
        # test is the container (prebuilt when FLOWOS_E2E_IMAGE names one). The whole-solution build here was a second build of
        # a tree the image already holds.
        Invoke-E2ETest
    }
    "dast" {
        # #11439 — the ZAP baseline scan on a runner (.github/workflows/dast.yml), against the same self-contained stack as `e2e`.
        # The image is built by the compose bring-up, so no solution build here.
        Invoke-DastScan
    }
    "ci" {
        if ($ChangeScope -eq "none") {
            # flowos-ops#2878: only living-rules files changed (scripts/tooling/ci-scope.ps1). No build, test,
            # format or publish can notice them (NoTestReadsALivingRulesFileTests), but a file that ships with
            # the repository still goes through lint and the secret scan. No build stamp: this proved nothing
            # about the tree a later push would build.
            Invoke-Lint
            Invoke-SecretScan
            foreach ($skipped in @("Build", "Test suites", "Format check", "Release publish")) {
                Write-SkippedStep -Name $skipped -Reason "change scope none"
            }
            break
        }
        Invoke-Restore
        # FlowOS#4204: the cheap non-.NET checks run first, same reasoning as `format` running right
        # after `restore` (#797/#803) — a lint finding should fail before a full build+test, not after.
        # No -Enforce here: the priority surface (dev.ps1, .githooks/*.ps1) is already unconditionally
        # blocking inside Invoke-Lint. -Enforce would additionally block on scripts/tooling and
        # tests/Scripts, whose baseline (5 findings today) is a stated, deliberate lag — the same
        # advisory-until-triaged shape `ci` gives the standalone `security` stage, just inverted (there
        # `ci` promotes advisory-by-default to blocking; here `ci` must NOT promote a surface the DoD
        # explicitly left advisory). FLOWOS_HOOK_LINT=1 still enforces it locally for whoever wants to.
        Invoke-Lint
        # FlowOS#4209: `ci` is the local mirror of the pipeline, and the pipeline now BLOCKS on a
        # vulnerable dependency (its `audit` step). Enforcing here — unlike the standalone `security`
        # stage, which stays non-blocking per repo convention — is what keeps a local green and a CI
        # green meaning the same thing. Costs ~12s.
        Invoke-Security -Enforce
        # #11154: one compilation, in the configuration that ships. An explicit -Configuration still wins.
        if (-not $PSBoundParameters.ContainsKey('Configuration')) { $Configuration = "Release" }
        # FlowOS#5256: -StrictWarnings, so this ONE compilation is the analyzer gate. It replaces the
        # gating half of the `Format Check` step below, which used to compile the solution a second
        # time to fail on diagnostics this build had already computed and then discarded.
        Invoke-Build -NoRestore -StrictWarnings
        # FlowOS#12611 (E): coverage is collected again, as one Cobertura file per test assembly under
        # artifacts/coverage, which the workflow uploads to Codecov. It was switched off on 2026-09-02 (#4942)
        # while red checks were investigated; that investigation was never done, and the owner asked for it back.
        Invoke-Test -NoBuild -CollectCoverage -SkipContainerSuites:($ChangeScope -eq "light")
        # FlowOS#5256: whitespace only. The `analyzers` pass (2m11s of the step's 2m12s here) is now
        # the strict build above; `style` gates at a severity no rule in .editorconfig reaches. Both
        # halves of that claim, and what would make them stop holding, are on Invoke-Format.
        Invoke-Format -VerifyOnly -WhitespaceOnly
        # FlowOS#4918: the twelfth pipeline step. `ci` claims to be the local mirror of the pipeline,
        # and it mirrored eleven of twelve — Invoke-Security is the `audit` step (vulnerable NuGet
        # packages), NOT `secrets`; gitleaks existed here only as an installer and was never called.
        # A GitHub Actions workflow that runs this stage would therefore have been quieter than the
        # node pipeline by exactly the check that looks for leaked keys.
        Invoke-SecretScan
        # FlowOS#5215: the gate must build what SHIPS. Last, because it is the most expensive step.
        if ($ChangeScope -eq "light") {
            Write-Host "==> Release publish SKIPPED by change scope 'light' — no file the container builds from changed." -ForegroundColor Yellow
            Write-SkippedStep -Name "Release publish (the container's own build of src/Web/FlowOS.Web)" -Reason "change scope light"
        }
        else {
            Invoke-ReleasePublishCheck -NoBuild:($Configuration -eq "Release")
            # A light run did not run every suite, so it must not leave the stamp that tells the pre-push
            # hook a full `ci` already passed on this tree.
            Write-BuildStamp -Stage "ci"
        }
    }
    "nightly" {
        # #11149 — the scheduled full run (.github/workflows/nightly.yml): every suite including the container-backed
        # ones, with coverage, and the coverage figure in ci-summary.json (flowos-ops#3067 reads it). Same steps as the
        # `integration` stage plus the figure; strict build so it compiles what `ci` compiles. Not a gate and no
        # build stamp: it proves nothing a later push could lean on.
        Invoke-Restore
        Invoke-Build -NoRestore -StrictWarnings
        Invoke-Test -NoBuild -CollectCoverage
        Invoke-ContainerTest -NoBuild -CollectCoverage
        Invoke-CoverageReport
        Invoke-CoverageFigure
    }
    "canary" {
        # #11160 — the net11 canary (.github/workflows/net11-canary.yml): the same solution built and tested on net11.0
        # with the central pins moved to their 11.x line, so the net11 debt can be watched shrinking instead of met at the
        # migration. NOT a gate: it never throws on a failing build or test, it writes artifacts/net11-canary.md|json
        # (compile errors, warnings by code, failing tests by cause, delta to -Previous) and the workflow reports it.
        # Production stays on net10: the pins and the SDK switch happen in THIS working copy only, which is a runner's
        # throw-away checkout (never run it on a tree you want to keep; it rewrites Directory.Packages.props and global.json).
        $env:FlowOsTfm = "net11.0"
        $canaryResults = Join-Path "artifacts" "net11-test-results"
        $canaryLog = Join-Path "artifacts" "net11-build.log"
        New-Item -ItemType Directory -Force -Path "artifacts" | Out-Null

        Invoke-Step -Name "net11 pins and SDK" -Action {
            & pwsh -NoProfile -File (Join-Path $repoRoot "scripts/tooling/net11-pins.ps1")
            if ($LASTEXITCODE -ne 0) { throw "net11-pins.ps1 failed." }
            @{ sdk = @{ version = "11.0.100"; rollForward = "latestFeature" } } | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath (Join-Path $repoRoot "global.json")
        }

        $buildExit = 1
        $testExit = ""
        Invoke-Step -Name "net11 restore and build ($Configuration, warnings stay warnings)" -Action {
            $restore = Invoke-DotNetCaptured -Arguments @("restore", $solutionPath, "--configfile", $nugetConfigPath)
            $build = Invoke-DotNetCaptured -Arguments @("build", $solutionPath, "-c", $Configuration, "--nologo", "-v", "minimal", "--no-restore", "-p:FlowOsStrictWarnings=false")
            ($restore.Output + $build.Output) | Set-Content -LiteralPath $canaryLog
            $script:buildExit = if ($restore.ExitCode -ne 0) { $restore.ExitCode } else { $build.ExitCode }
        }

        if ($buildExit -eq 0) {
            Invoke-Step -Name "net11 tests (no container suites: the canary reads compile and unit-level debt)" -Action {
                New-Item -ItemType Directory -Force -Path $canaryResults | Out-Null
                $test = Invoke-DotNetCaptured -Arguments @("test", $solutionPath, "-c", $Configuration, "--nologo", "-v", "minimal", "--no-build",
                    "--filter", "Category!=RequiresContainer&Category!=RequiresDocker&Category!=RequiresE2E&FullyQualifiedName!~FlowOS.Tests.Integration.",
                    "--logger:trx", "--results-directory", $canaryResults)
                $script:testExit = $test.ExitCode
            }
        }

        Invoke-Step -Name "net11 canary report" -Action {
            $reportArgs = @("-NoProfile", "-File", (Join-Path $repoRoot "scripts/tooling/net11-canary-report.ps1"),
                "-BuildLog", $canaryLog, "-TrxDirectory", $canaryResults, "-Out", "artifacts",
                "-BuildExitCode", "$buildExit", "-TestExitCode", "$testExit")
            $previous = Join-Path "artifacts" "previous/net11-canary.json"
            if (Test-Path -LiteralPath $previous) { $reportArgs += @("-Previous", $previous) }
            & pwsh @reportArgs
            if ($LASTEXITCODE -ne 0) { throw "net11-canary-report.ps1 found no build log." }
        }
    }
    "history-secrets" {
        # #11157 — the weekly full-history scan (.github/workflows/history-secrets.yml). No restore, no build: it reads git, not code.
        Invoke-HistorySecretScan
    }
    "ci-fast" {
        # FlowOS#7710: the set a push to a DRAFT pull request runs (docs/agents/coordination.md → Draft →
        # ready). It is `ci` without the two expensive steps — tests and the release-publish check —
        # in the same order and with the same enforcement as `ci`, so a finding here is a finding there.
        # No build stamp: a stamp tells the pre-push hook that `ci` passed, and this did not run the tests.
        Invoke-Restore
        Invoke-Lint
        Invoke-Security -Enforce
        Invoke-Build -NoRestore -StrictWarnings
        Invoke-Format -VerifyOnly -WhitespaceOnly
        Invoke-SecretScan
    }
    "format" {
        Invoke-Format
    }
    "lint" {
        Invoke-Lint
    }
    "migration" {
        if (-not $Module -or -not $Name) {
            throw "Usage: ./dev.ps1 migration -Module <ModuleFolderName> -Name <MigrationName>  (e.g. ./dev.ps1 migration -Module Payments -Name AddPaymentExpiry)"
        }
        Invoke-Migration -Module $Module -MigrationName $Name
    }
    "mutate" {
        if (-not $Module) {
            throw "Usage: ./dev.ps1 mutate -Module <ModuleFolderName>  (e.g. ./dev.ps1 mutate -Module Attendance)"
        }
        Invoke-Mutation -Module $Module
    }
    "security" {
        Invoke-Security
    }
    "setup" {
        Invoke-Setup
    }
    "tools" {
        Invoke-Tool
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

Write-StepTimingSummary -Stage $Stage -ChangeScope $ChangeScope
Write-Host "Stage '$Stage' completed successfully." -ForegroundColor Green
