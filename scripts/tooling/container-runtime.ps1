#Requires -Version 7.0
<#
.SYNOPSIS
    Resolves the container runtime endpoint the Testcontainers-backed suites need, and
    exports it into the process environment so `dotnet test` children inherit it.
.DESCRIPTION
    Dot-source this file. It answers one question — "can a container-backed test actually
    open a container right now, and through which endpoint" — and it answers it the way the
    consumer asks it, not the way the CLI answers it.

    That distinction is the whole point (FlowOS#3434). `podman info` succeeds via libpod with
    no docker-compat socket reachable at all, and a listening socket is still invisible to
    Testcontainers unless DOCKER_HOST names it. Both shapes produced the same failure: the
    probe said "runtime available", the suites ran, and every fixture constructor threw
    `Docker is either not running or misconfigured` — 76 environmental failures reported as
    test failures, with the working recipe living in one developer's ~/.bashrc.
#>

function Test-ContainerEndpoint {
    param([Parameter(Mandatory = $true)][string]$Endpoint)

    if ($Endpoint -match '^npipe://(?:\.|localhost)/pipe/(.+)$') {
        try {
            $pipe = [System.IO.Pipes.NamedPipeClientStream]::new('.', $Matches[1], [System.IO.Pipes.PipeDirection]::InOut)
            $pipe.Connect(500)
            $pipe.Dispose()
            return $true
        } catch { return $false }
    }

    if (-not (Get-Command "curl" -ErrorAction SilentlyContinue)) { return $false }

    try {
        if ($Endpoint -match '^unix://(/.*)$') {
            $socket = $Matches[1]
            # /run/podman/podman.sock lives in a root-owned directory: Test-Path raises
            # "Access to the path is denied" rather than returning false, which under the
            # caller's $ErrorActionPreference = "Stop" is a thrown error, not a probe result.
            if (-not (Test-Path -LiteralPath $socket -ErrorAction SilentlyContinue)) { return $false }
            $answer = & curl --silent --max-time 2 --unix-socket $socket "http://d/_ping" 2>$null
        }
        elseif ($Endpoint -match '^(?:tcp|http|https)://') {
            $url = ($Endpoint -replace '^tcp://', 'http://').TrimEnd('/') + "/_ping"
            $answer = & curl --silent --max-time 2 $url 2>$null
        }
        else { return $false }

        return $LASTEXITCODE -eq 0 -and $answer -match "OK"
    } catch { return $false }
}

function Get-ContainerEndpointCandidate {
    $candidates = @()

    if ($IsWindows) {
        $candidates += "npipe://./pipe/docker_engine"
        return $candidates
    }

    if ($env:XDG_RUNTIME_DIR) {
        $candidates += "unix://$(Join-Path $env:XDG_RUNTIME_DIR 'podman/podman.sock')"
    }
    else {
        # A bare systemd unit or a cron shell has no XDG_RUNTIME_DIR; the socket is still there.
        $uid = & id -u 2>$null
        if ($LASTEXITCODE -eq 0 -and $uid) { $candidates += "unix:///run/user/$uid/podman/podman.sock" }
    }

    $candidates += "unix:///run/podman/podman.sock"
    $candidates += "unix:///var/run/docker.sock"
    return $candidates
}

function Start-PodmanUserSocket {
    # The one function here that actually changes the machine's state, so it is the one that declares
    # SupportsShouldProcess — the sibling helpers only read. Under -WhatIf the socket is left alone and
    # the caller is told the start did not happen, which is the honest answer rather than a claimed one.
    [CmdletBinding(SupportsShouldProcess)]
    [OutputType([bool])]
    param()

    if ($IsWindows) { return $false }
    if (-not (Get-Command "systemctl" -ErrorAction SilentlyContinue)) { return $false }
    if (-not $PSCmdlet.ShouldProcess("podman.socket", "systemctl --user start")) { return $false }

    & systemctl --user start podman.socket *>$null
    return $LASTEXITCODE -eq 0
}

function Resolve-ContainerEndpoint {
    param(
        [string[]]$Candidates,
        [scriptblock]$Probe,
        [scriptblock]$Starter,
        [switch]$NoAutoStart,
        [AllowNull()][string]$PresetDockerHost
    )

    if (-not $PSBoundParameters.ContainsKey('PresetDockerHost')) { $PresetDockerHost = $env:DOCKER_HOST }
    if (-not $Candidates) { $Candidates = Get-ContainerEndpointCandidate }
    if (-not $Probe) { $Probe = { param($e) Test-ContainerEndpoint -Endpoint $e } }
    if (-not $Starter) { $Starter = { Start-PodmanUserSocket } }

    $result = [pscustomobject]@{
        Reachable   = $false
        Endpoint    = $null
        Source      = 'none'
        AutoStarted = $false
        Detail      = 'no container runtime endpoint answered'
    }

    # A preset DOCKER_HOST is honoured only if it actually answers. A stale one (a machine that
    # has since stopped, a path from another host) must lose to a working candidate rather than
    # silently steering every suite at a dead socket.
    if ($PresetDockerHost) {
        if (& $Probe $PresetDockerHost) {
            $result.Reachable = $true
            $result.Endpoint = $PresetDockerHost
            $result.Source = 'DOCKER_HOST'
            $result.Detail = "preset DOCKER_HOST $PresetDockerHost"
            return $result
        }
        $result.Detail = "preset DOCKER_HOST $PresetDockerHost does not answer"
    }

    foreach ($candidate in $Candidates) {
        if (& $Probe $candidate) {
            $result.Reachable = $true
            $result.Endpoint = $candidate
            $result.Source = if ($candidate -match 'podman') { 'podman-socket' } elseif ($candidate -match 'npipe') { 'named-pipe' } else { 'docker-socket' }
            $result.Detail = $candidate
            return $result
        }
    }

    if (-not $NoAutoStart) {
        if (& $Starter) {
            foreach ($candidate in $Candidates) {
                if (& $Probe $candidate) {
                    $result.Reachable = $true
                    $result.Endpoint = $candidate
                    $result.Source = if ($candidate -match 'podman') { 'podman-socket' } elseif ($candidate -match 'npipe') { 'named-pipe' } else { 'docker-socket' }
                    $result.AutoStarted = $true
                    $result.Detail = "$candidate (started podman.socket)"
                    return $result
                }
            }
        }
        $result.Detail = "no endpoint answered, and starting podman.socket did not produce one"
    }

    return $result
}

function Get-ContainerRuntimeStartHint {
    if ($IsWindows) { return "start it with: podman machine start" }
    return "start it with: systemctl --user start podman.socket  (or: podman machine start)"
}

function Initialize-ContainerRuntimeEnv {
    param([Parameter(Mandatory = $true)]$Resolution)

    if (-not $Resolution.Reachable) { return @() }

    $applied = @()

    if ($env:DOCKER_HOST -ne $Resolution.Endpoint) {
        $env:DOCKER_HOST = $Resolution.Endpoint
        $applied += "DOCKER_HOST=$($Resolution.Endpoint)"
    }

    if ($Resolution.Endpoint -match '^unix://(/.*)$') {
        $socket = $Matches[1]
        if ($env:TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE -ne $socket) {
            $env:TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE = $socket
            $applied += "TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE=$socket"
        }
    }

    # Ryuk (the reaper container) cannot bind-mount the API socket under rootless podman, so it
    # fails the container it is supposed to clean up after. Disabled only for podman endpoints;
    # a real Docker socket keeps the reaper.
    if ($Resolution.Source -eq 'podman-socket' -and -not $env:TESTCONTAINERS_RYUK_DISABLED) {
        $env:TESTCONTAINERS_RYUK_DISABLED = "true"
        $applied += "TESTCONTAINERS_RYUK_DISABLED=true"
    }

    return $applied
}
