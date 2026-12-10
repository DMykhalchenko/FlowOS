#Requires -Version 7
<#
.SYNOPSIS
    Brings the repository's GitHub labels into line with .github/labels.json (#2313).

.DESCRIPTION
    The manifest is the source of truth; GitHub is the projection. This script is the only thing that
    should ever create, recolour, or delete a label — a label clicked into existence in the GitHub UI is
    a label no tool was taught to read.

    It does three things, in this order:

      1. CREATE / UPDATE every canonical label (name, colour, description).
      2. MIGRATE every retired label that has a `replaceWith`: each OPEN issue or PR carrying it gains the
         replacement (unless it already has it). Closed items are not touched — see below.
      3. DELETE every retired label from the repository.

    Why open items only: a label carries a signal for work that is still moving. Deleting a label does
    remove it from closed history, and that is accepted deliberately — the retired families were read by
    NO tool (verified: no workflow, script, or inferrer mentions `area:`), so their presence on a closed
    issue is decoration, and rewriting hundreds of archived items to preserve decoration is churn with a
    real cost (webhooks, daemon sync, notifications) and no reader.

    Dry-run is the default. Nothing mutates without -Apply.

.PARAMETER Repo
    owner/name. Defaults to the repo of the current directory's git remote.

.PARAMETER Apply
    Actually mutate GitHub. Without it, the script prints the plan and exits 2 if there is drift.

.EXAMPLE
    ./scripts/tooling/labels-reconcile.ps1                 # plan only; exit 2 on drift
    ./scripts/tooling/labels-reconcile.ps1 -Apply          # reconcile
#>
[CmdletBinding()]
param(
    [string]$Repo,
    [switch]$Apply
)

$ErrorActionPreference = 'Stop'

if (-not (Get-Command gh -ErrorAction SilentlyContinue)) {
    Write-Error 'gh CLI is required.'
}

if (-not $Repo) {
    $Repo = (gh repo view --json nameWithOwner --jq '.nameWithOwner')
}

$manifestPath = Join-Path $PSScriptRoot '../../.github/labels.json'
$manifest = Get-Content -Raw -Path $manifestPath | ConvertFrom-Json

$live = gh label list --repo $Repo --limit 300 --json name,color,description | ConvertFrom-Json
$liveByName = @{}
foreach ($l in $live) { $liveByName[$l.name] = $l }

$plan = [System.Collections.Generic.List[string]]::new()

function Invoke-Step {
    param([string]$Description, [scriptblock]$Action)
    $plan.Add($Description) | Out-Null
    if ($Apply) {
        & $Action
        Write-Host "  ✓ $Description"
    }
    else {
        Write-Host "  · $Description"
    }
}

Write-Host "Reconciling labels of $Repo against .github/labels.json$(if (-not $Apply) { ' (dry-run)' })`n"

# ---- 1. canonical labels exist, with the manifest's colour and description --------------------------
Write-Host 'Canonical:'
foreach ($label in $manifest.canonical) {
    $existing = $liveByName[$label.name]
    if (-not $existing) {
        Invoke-Step "create  $($label.name)" {
            gh label create $label.name --repo $Repo --color $label.color --description $label.description | Out-Null
        }.GetNewClosure()
    }
    elseif ($existing.color -ne $label.color -or $existing.description -ne $label.description) {
        Invoke-Step "update  $($label.name)  (colour/description drift)" {
            gh label edit $label.name --repo $Repo --color $label.color --description $label.description | Out-Null
        }.GetNewClosure()
    }
}

# ---- 2. migrate open items off retired labels, then 3. delete the labels ----------------------------
Write-Host "`nRetired:"
foreach ($label in $manifest.retired) {
    if (-not $liveByName.ContainsKey($label.name)) { continue }

    if ($label.replaceWith) {
        # @() — one carrier converts to a single object, which has no `+` (#12546: area:redesign, one open item).
        $carriers = @(gh issue list --repo $Repo --label $label.name --state open --limit 300 --json number,labels |
                ConvertFrom-Json)
        $carriers += @(gh pr list --repo $Repo --label $label.name --state open --limit 300 --json number,labels |
                ConvertFrom-Json)

        foreach ($item in $carriers) {
            if ($item.labels.name -contains $label.replaceWith) { continue }
            Invoke-Step "migrate #$($item.number)  $($label.name) → $($label.replaceWith)" {
                gh issue edit $item.number --repo $Repo --add-label $label.replaceWith | Out-Null
            }.GetNewClosure()
        }
    }

    Invoke-Step "delete  $($label.name)" {
        gh label delete $label.name --repo $Repo --yes | Out-Null
    }.GetNewClosure()
}

# ---- report -----------------------------------------------------------------------------------------
$canonicalNames = $manifest.canonical.name
$retiredNames = $manifest.retired.name
$unknown = $live | Where-Object { $canonicalNames -notcontains $_.name -and $retiredNames -notcontains $_.name }

if ($unknown) {
    Write-Host "`nUnknown to the manifest (neither canonical nor retired) — decide, don't leave them:" -ForegroundColor Yellow
    foreach ($u in $unknown) { Write-Host "  ? $($u.name)" -ForegroundColor Yellow }
}

Write-Host ''
if ($plan.Count -eq 0 -and -not $unknown) {
    Write-Host 'GitHub already matches the manifest.' -ForegroundColor Green
    exit 0
}

if ($Apply) {
    Write-Host "Applied $($plan.Count) change(s)." -ForegroundColor Green
    if ($unknown) { exit 2 }
    exit 0
}

Write-Host "$($plan.Count) change(s) pending. Re-run with -Apply." -ForegroundColor Yellow
exit 2
