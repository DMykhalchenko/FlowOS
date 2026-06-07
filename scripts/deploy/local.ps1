#Requires -Version 7
<#
.SYNOPSIS
  FlowOS Phase 1 local deploy — Podman Compose on the local machine.

.DESCRIPTION
  Steps (per cd-spec.md §3.2):
    1. Verify CI is green for the target ref.
    2. Build Podman image with layer cache.
    3. Backup PostgreSQL before migration.
    4. Run EF Core migrations.
    5. Deploy with podman compose up -d.
    6. Health-verify (liveness → readiness → deep).
    7. Write release record.

  Secrets are never in this file — load them from a local .env file
  (see .env.example). The compose.yaml must source the same .env.

.PARAMETER Ref
  Git ref (commit SHA, tag, or branch) to deploy. Defaults to HEAD of main.

.PARAMETER Force
  Skip CI-green check. Discouraged — only for local dev when CI is not wired.

.PARAMETER SkipBackup
  Skip DB backup. Only safe when no migrations are included.

.EXAMPLE
  ./scripts/deploy/local.ps1
  ./scripts/deploy/local.ps1 -Ref abc1234 -Force
#>
param(
    [string]$Ref = '',
    [switch]$Force,
    [switch]$SkipBackup
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$RepoRoot   = (git -C $PSScriptRoot rev-parse --show-toplevel)
$BackupDir  = Join-Path $RepoRoot '.flowos-tooling' 'deploy' 'backups'
$RecordDir  = Join-Path $RepoRoot '.flowos-tooling' 'deploy' 'records'
$EnvFile    = Join-Path $RepoRoot '.env'
$ComposeFile = Join-Path $RepoRoot 'compose.yaml'

function Step([string]$Name) { Write-Host "`n==> $Name" -ForegroundColor Cyan }
function Ok([string]$Msg)    { Write-Host "    OK  $Msg" -ForegroundColor Green }
function Err([string]$Msg)   { Write-Host "    ERR $Msg" -ForegroundColor Red; exit 1 }

function Get-EnvValue([string]$Key, [string]$Default) {
    if (Test-Path $EnvFile) {
        $line = Get-Content $EnvFile | Where-Object { $_ -match "^$Key=" } | Select-Object -First 1
        if ($line) {
            $value = ($line -replace "^$Key=", '').Trim()
            if ($value) { return $value }
        }
    }
    return $Default
}

function Test-DbReachable([string]$DbHost, [int]$Port) {
    $client = [System.Net.Sockets.TcpClient]::new()
    try {
        $connect = $client.BeginConnect($DbHost, $Port, $null, $null)
        if ($connect.AsyncWaitHandle.WaitOne(3000) -and $client.Connected) {
            $client.EndConnect($connect)
            return $true
        }
        return $false
    } catch {
        return $false
    } finally {
        $client.Dispose()
    }
}

# ── 0. Resolve ref ────────────────────────────────────────────────────────────
if (-not $Ref) { $Ref = git -C $RepoRoot rev-parse HEAD }
$ShortSha = $Ref.Substring(0, [Math]::Min(8, $Ref.Length))
$Timestamp = (Get-Date -Format 'yyyy-MM-dd_HH-mm-ss')

Step "Deploy ref $ShortSha at $Timestamp"

# ── 1. Verify CI green ────────────────────────────────────────────────────────
if (-not $Force) {
    Step "Verify CI green for $ShortSha"
    Write-Host "    SKIP CI-green check requires GitHub token (set GITHUB_TOKEN and remove this line)."
    Write-Host "    Pass -Force to bypass, or wire gh api check-runs here."
    # Wire-up: gh api repos/{owner}/{repo}/commits/{sha}/check-runs --jq '.check_runs[]|select(.name=="Build / Test / Lint")|.conclusion'
    # Fail if conclusion != 'success'.
} else {
    Write-Host "    WARN -Force: CI-green check skipped." -ForegroundColor Yellow
}

# ── 2. Build image ────────────────────────────────────────────────────────────
Step "Build Podman image"
$ImageTag = "flowos-web:$ShortSha-local"

Push-Location $RepoRoot
try {
    podman build --file Containerfile --tag $ImageTag --layers .
    if ($LASTEXITCODE -ne 0) { Err "Podman build failed." }
    Ok "Image: $ImageTag"
} finally { Pop-Location }

# ── Resolve DB connection (used by backup + migrations) ───────────────────────
$PgHost = Get-EnvValue 'POSTGRES_HOST' 'localhost'
$PgPort = [int](Get-EnvValue 'POSTGRES_PORT' '5432')
$PgUser = Get-EnvValue 'POSTGRES_USER' 'flowos'
$PgDb   = Get-EnvValue 'POSTGRES_DB' 'flowos'
$env:PGPASSWORD = Get-EnvValue 'POSTGRES_PASSWORD' 'flowos_dev'

# ── 2b. Start database ────────────────────────────────────────────────────────
# Migrations (step 4) run against the DB from the host, BEFORE the full stack is
# brought up (step 5). Start just the db service first and wait for it to accept
# connections, otherwise the backup and migration steps have nothing to talk to.
Step "Start database service"
Push-Location $RepoRoot
try {
    podman compose -f $ComposeFile up -d db
    if ($LASTEXITCODE -ne 0) { Err "Failed to start db service." }
} finally { Pop-Location }

$dbDeadline = (Get-Date).AddSeconds(60)
while (-not (Test-DbReachable $PgHost $PgPort)) {
    if ((Get-Date) -ge $dbDeadline) { Err "Database did not become reachable at ${PgHost}:${PgPort} within 60s." }
    Start-Sleep -Seconds 2
}
Ok "Database reachable at ${PgHost}:${PgPort}"

# ── 3. Backup DB ──────────────────────────────────────────────────────────────
if (-not $SkipBackup) {
    Step "Backup PostgreSQL"
    New-Item -ItemType Directory -Force $BackupDir | Out-Null
    $BackupFile = Join-Path $BackupDir "pre-deploy_${Timestamp}_${ShortSha}.pgdump"

    # A pre-migration backup only makes sense if there is an existing DB to dump.
    # A freshly-started db has the (empty) target database, so this still succeeds;
    # only skip if the DB is somehow unreachable despite the start step above.
    if (-not (Test-DbReachable $PgHost $PgPort)) {
        Write-Host "    WARN PostgreSQL not reachable at ${PgHost}:${PgPort} — nothing to back up (first deploy or stack stopped). Skipping backup." -ForegroundColor Yellow
        $BackupFile = '(skipped — db not running)'
    } else {
        pg_dump -h $PgHost -p $PgPort -U $PgUser -d $PgDb -F c -f $BackupFile
        if ($LASTEXITCODE -ne 0) { Err "pg_dump failed. Aborting deploy." }
        Ok "Backup: $BackupFile"
    }
} else {
    Write-Host "    WARN -SkipBackup: DB backup skipped." -ForegroundColor Yellow
    $BackupFile = '(skipped)'
}

# ── 4. Run migrations ─────────────────────────────────────────────────────────
Step "Run EF Core migrations"
Push-Location $RepoRoot
try {
    # dotnet-ef is a repo-local tool pinned in .config/dotnet-tools.json.
    dotnet tool restore
    if ($LASTEXITCODE -ne 0) { Err "dotnet tool restore failed (could not provision dotnet-ef)." }

    # Only appsettings.Development.json carries the localhost connection strings;
    # the default (Production) appsettings leaves them empty. Run EF as Development
    # so design-time config resolves the local DB.
    if (-not $env:ASPNETCORE_ENVIRONMENT) { $env:ASPNETCORE_ENVIRONMENT = 'Development' }

    $WebProject = Join-Path 'src' 'Web' 'FlowOS.Web' 'FlowOS.Web.csproj'
    $Contexts = @(
        'PlatformDbContext', 'SchedulingDbContext', 'BookingDbContext',
        'AttendanceDbContext', 'CrmDbContext', 'MembershipsDbContext',
        'NotificationsDbContext', 'PaymentsDbContext', 'PractitionerDbContext',
        'GamificationDbContext', 'IntegrationsDbContext', 'ShopDbContext'
    )
    foreach ($ctx in $Contexts) {
        Write-Host "    Migrating $ctx..." -ForegroundColor DarkGray
        dotnet tool run dotnet-ef database update --project $WebProject --context $ctx 2>&1 | Tee-Object -Variable MigrationOutput
        if ($LASTEXITCODE -ne 0) {
            Write-Host $MigrationOutput
            Err "Migrations failed for $ctx. Old containers left running. Restore from backup: $BackupFile"
        }
    }
    Ok "Migrations applied."
} finally { Pop-Location }

# ── 5. Deploy ─────────────────────────────────────────────────────────────────
Step "Deploy with podman compose"
Push-Location $RepoRoot
try {
    # Update compose.yaml to use the new image tag for the web service
    $env:FLOWOS_IMAGE_TAG = $ImageTag
    podman compose -f $ComposeFile up -d --remove-orphans
    if ($LASTEXITCODE -ne 0) { Err "podman compose up failed." }
    Ok "Containers started."
} finally { Pop-Location }

# ── 6. Health verify ──────────────────────────────────────────────────────────
Step "Health verify"
& "$PSScriptRoot/health-check.ps1" -BaseUrl 'http://localhost:8080'

# ── 7. Release record ─────────────────────────────────────────────────────────
Step "Write release record"
New-Item -ItemType Directory -Force $RecordDir | Out-Null
$Record = [ordered]@{
    sha        = $Ref
    short_sha  = $ShortSha
    timestamp  = $Timestamp
    image_tag  = $ImageTag
    backup     = $BackupFile
    rollback   = @{
        instructions = "podman compose down; podman compose -f compose.yaml up -d --image <previous-tag>; pg_restore from $BackupFile if needed"
    }
}
$RecordFile = Join-Path $RecordDir "release_${Timestamp}_${ShortSha}.json"
$Record | ConvertTo-Json -Depth 5 | Set-Content $RecordFile
Ok "Record: $RecordFile"

Write-Host "`nDeploy complete." -ForegroundColor Green
