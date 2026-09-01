#Requires -Version 7.0
<#
.SYNOPSIS
    Validates container runtime endpoint resolution used by dev.ps1 (FlowOS#3434).
.DESCRIPTION
    Dot-sources the REAL scripts/tooling/container-runtime.ps1 and drives it with injected
    probe/starter delegates, so a change to the resolver is caught here rather than by 76
    environmental test failures on someone's machine. A copy of the logic would prove nothing.

    Run with: pwsh tests/Scripts/Test-ContainerRuntimeDetection.ps1
#>

$ErrorActionPreference = "Stop"
$failures = 0

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "../..")).Path
. (Join-Path $repoRoot "scripts/tooling/container-runtime.ps1")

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

# Not `New-Probe`: `New-` is on PSScriptAnalyzer's state-changing verb list, and this builds an
# in-memory closure that touches nothing. Declaring SupportsShouldProcess to satisfy the rule would
# advertise a side effect the function does not have.
function Get-StubProbe {
    param([string[]]$Answering)
    return { param($endpoint) $Answering -contains $endpoint }.GetNewClosure()
}

$podman = "unix:///run/user/1000/podman/podman.sock"
$docker = "unix:///var/run/docker.sock"
$candidates = @($podman, $docker)

# A preset DOCKER_HOST that answers is honoured as-is.
$r = Resolve-ContainerEndpoint -Candidates $candidates -Probe (Get-StubProbe @($podman, $docker)) `
    -Starter { $false } -PresetDockerHost $docker
Assert-Equal $true    $r.Reachable "preset DOCKER_HOST that answers is reachable"
Assert-Equal $docker  $r.Endpoint  "preset DOCKER_HOST is used verbatim"
Assert-Equal 'DOCKER_HOST' $r.Source "preset DOCKER_HOST is reported as its own source"

# A stale preset must lose to a working candidate — otherwise every suite is pointed at a dead socket.
$r = Resolve-ContainerEndpoint -Candidates $candidates -Probe (Get-StubProbe @($podman)) `
    -Starter { $false } -PresetDockerHost "unix:///run/user/1000/podman/stale.sock"
Assert-Equal $true    $r.Reachable "stale preset falls through to a live candidate"
Assert-Equal $podman  $r.Endpoint  "live candidate replaces the stale preset"
Assert-Equal 'podman-socket' $r.Source "podman candidate is reported as podman-socket"

# No preset, podman answers.
$r = Resolve-ContainerEndpoint -Candidates $candidates -Probe (Get-StubProbe @($podman)) `
    -Starter { $false } -PresetDockerHost $null
Assert-Equal $true   $r.Reachable   "podman socket alone is enough"
Assert-Equal $false  $r.AutoStarted "no auto-start when a candidate already answers"

# Nothing answers, and starting the socket does not help: NOT reachable — the caller must skip,
# never hand the suites an endpoint that is not there.
$r = Resolve-ContainerEndpoint -Candidates $candidates -Probe (Get-StubProbe @()) `
    -Starter { $true } -PresetDockerHost $null
Assert-Equal $false  $r.Reachable "unreachable when no endpoint answers even after a start attempt"
Assert-Equal 'none'  $r.Source    "unreachable resolution carries no source"

# Nothing answers until the starter runs — the auto-start path, reported as such.
$script:started = $false
$probeAfterStart = { param($endpoint) $script:started -and $endpoint -eq $podman }
$r = Resolve-ContainerEndpoint -Candidates $candidates -Probe $probeAfterStart `
    -Starter { $script:started = $true; $true } -PresetDockerHost $null
Assert-Equal $true   $r.Reachable   "reachable after podman.socket is started"
Assert-Equal $true   $r.AutoStarted "auto-start is reported, so a green run says how it got there"

# -NoAutoStart never starts anything.
$script:started = $false
$r = Resolve-ContainerEndpoint -Candidates $candidates -Probe $probeAfterStart `
    -Starter { $script:started = $true; $true } -NoAutoStart -PresetDockerHost $null
Assert-Equal $false  $r.Reachable "NoAutoStart leaves an unreachable endpoint unreachable"
Assert-Equal $false  $script:started "NoAutoStart does not invoke the starter"

# The exports are the point: a reachable podman endpoint must reach the child dotnet process.
$savedHost = $env:DOCKER_HOST
$savedOverride = $env:TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE
$savedRyuk = $env:TESTCONTAINERS_RYUK_DISABLED
try {
    $env:DOCKER_HOST = $null
    $env:TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE = $null
    $env:TESTCONTAINERS_RYUK_DISABLED = $null

    $resolution = [pscustomobject]@{ Reachable = $true; Endpoint = $podman; Source = 'podman-socket'; AutoStarted = $false; Detail = $podman }
    $applied = Initialize-ContainerRuntimeEnv -Resolution $resolution
    Assert-Equal $podman $env:DOCKER_HOST "DOCKER_HOST is exported for the child process"
    Assert-Equal "/run/user/1000/podman/podman.sock" $env:TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE "socket override is exported"
    Assert-Equal "true" $env:TESTCONTAINERS_RYUK_DISABLED "Ryuk is disabled for rootless podman"
    Assert-Equal 3 $applied.Count "every applied export is reported for the run log"

    # A real Docker socket keeps the reaper.
    $env:TESTCONTAINERS_RYUK_DISABLED = $null
    $resolution = [pscustomobject]@{ Reachable = $true; Endpoint = $docker; Source = 'docker-socket'; AutoStarted = $false; Detail = $docker }
    Initialize-ContainerRuntimeEnv -Resolution $resolution | Out-Null
    Assert-Equal $null $env:TESTCONTAINERS_RYUK_DISABLED "Ryuk stays enabled on a real Docker socket"

    # An unreachable resolution exports nothing — no half-configured environment.
    $env:DOCKER_HOST = "unix:///nope.sock"
    $resolution = [pscustomobject]@{ Reachable = $false; Endpoint = $null; Source = 'none'; AutoStarted = $false; Detail = 'none' }
    $applied = Initialize-ContainerRuntimeEnv -Resolution $resolution
    Assert-Equal 0 $applied.Count "an unreachable resolution exports nothing"
    Assert-Equal "unix:///nope.sock" $env:DOCKER_HOST "an unreachable resolution leaves the environment untouched"
}
finally {
    $env:DOCKER_HOST = $savedHost
    $env:TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE = $savedOverride
    $env:TESTCONTAINERS_RYUK_DISABLED = $savedRyuk
}

if ($failures -gt 0) {
    Write-Host "`n$failures test(s) failed." -ForegroundColor Red
    exit 1
}
else {
    Write-Host "`nAll tests passed." -ForegroundColor Green
    exit 0
}
