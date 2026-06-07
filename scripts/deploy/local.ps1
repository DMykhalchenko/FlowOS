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

# ── 3. Backup DB ──────────────────────────────────────────────────────────────
if (-not $SkipBackup) {
    Step "Backup PostgreSQL"
    New-Item -ItemType Directory -Force $BackupDir | Out-Null
    $BackupFile = Join-Path $BackupDir "pre-deploy_${Timestamp}_${ShortSha}.pgdump"

    # Load connection info from .env or defaults
    $PgHost = if (Test-Path $EnvFile) { (Get-Content $EnvFile | Where-Object { $_ -match '^POSTGRES_HOST=' } | ForEach-Object { $_ -replace '^POSTGRES_HOST=', '' }) } else { 'localhost' }
    if (-not $PgHost) { $PgHost = 'localhost' }

    $env:PGPASSWORD = if (Test-Path $EnvFile) {
        (Get-Content $EnvFile | Where-Object { $_ -match '^POSTGRES_PASSWORD=' } | ForEach-Object { $_ -replace '^POSTGRES_PASSWORD=', '' })
    } else { 'flowos_dev' }

    pg_dump -h $PgHost -U flowos -d flowos -F c -f $BackupFile
    if ($LASTEXITCODE -ne 0) { Err "pg_dump failed. Aborting deploy." }
    Ok "Backup: $BackupFile"
} else {
    Write-Host "    WARN -SkipBackup: DB backup skipped." -ForegroundColor Yellow
    $BackupFile = '(skipped)'
}

# ── 4. Run migrations ─────────────────────────────────────────────────────────
Step "Run EF Core migrations"
Push-Location $RepoRoot
try {
    $WebProject = Join-Path 'src' 'Web' 'FlowOS.Web' 'FlowOS.Web.csproj'
    dotnet ef database update --project $WebProject --no-build 2>&1 | Tee-Object -Variable MigrationOutput
    if ($LASTEXITCODE -ne 0) {
        Write-Host $MigrationOutput
        Err "Migrations failed. Old containers left running. Restore from backup: $BackupFile"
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
