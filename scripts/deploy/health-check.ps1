#Requires -Version 7
<#
.SYNOPSIS
  Poll FlowOS health endpoints after deploy and fail if not healthy.

.PARAMETER BaseUrl
  Base URL of the running app. Default: http://localhost:8080

.PARAMETER TimeoutSeconds
  Total time to wait before failing. Default: 60
#>
param(
    [string]$BaseUrl = 'http://localhost:8080',
    [int]$TimeoutSeconds = 60
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Poll([string]$Name, [string]$Url) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    Write-Host "    Polling $Name ..."
    while ((Get-Date) -lt $deadline) {
        try {
            $res = Invoke-WebRequest -Uri $Url -UseBasicParsing -TimeoutSec 5
            if ($res.StatusCode -eq 200) {
                Write-Host "    OK  $Name (200)" -ForegroundColor Green
                return
            }
        } catch { }
        Start-Sleep -Seconds 3
    }
    Write-Host "    ERR $Name did not become healthy within ${TimeoutSeconds}s." -ForegroundColor Red
    exit 1
}

Poll 'liveness'  "$BaseUrl/health/live"
Poll 'readiness' "$BaseUrl/health/ready"
