#Requires -Version 7.0
<#
.SYNOPSIS
    Validates scripts/tooling/mockup-board-check.ps1 — a board-index row that flips between «нет доски» and a board names its mockup (flowos-ops#3128).
.DESCRIPTION
    Builds a throwaway git repository with docs/ui/redesign/board-index.md and one component, then pins the Gallery case of 2026-11-24: the row becomes a board while the
    mockup still opens «No board» — the finding names that mockup and -Strict makes it exit 2. The controls: a mockup that was changed with its row, a row edit that does
    not move the marker, a component with no mockup, and the opposite flip (a board row back to «нет доски») each report nothing or say so, so the instrument has shown it can answer «no».

    Run with: pwsh tests/Scripts/Test-MockupBoardCheck.ps1
#>

$ErrorActionPreference = "Stop"
$failures = 0
$script = (Resolve-Path (Join-Path $PSScriptRoot "../../scripts/tooling/mockup-board-check.ps1")).Path

function Assert-True {
    param([bool]$Condition, [string]$Label)
    if (-not $Condition) { Write-Host "FAIL: $Label" -ForegroundColor Red; $script:failures++ }
    else { Write-Host "PASS: $Label" -ForegroundColor Green }
}

# Run from the pre-commit hook this process inherits GIT_DIR / GIT_INDEX_FILE / GIT_WORK_TREE, which make `git -C <temp> init` act on the REAL repository
# (flowos-ops#2778; same cause as Test-HelpCheck.ps1).
foreach ($name in @("GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_COMMON_DIR", "GIT_PREFIX", "GIT_OBJECT_DIRECTORY", "GIT_ALTERNATE_OBJECT_DIRECTORIES", "GIT_NAMESPACE")) {
    Remove-Item -Path "Env:$name" -ErrorAction SilentlyContinue
}

function Invoke-TestGit { & git -C $repo @args 2>&1 | Out-Null }

function Invoke-Check {
    param([string[]]$Arguments)
    $out = & pwsh -NoProfile -File $script -Root $repo @Arguments 2>&1 | Out-String
    return @{ Out = $out; Code = $LASTEXITCODE }
}

function Write-IndexRow {
    param([string[]]$Rows)
    Set-Content (Join-Path $repo 'docs/ui/redesign/board-index.md') (@('| Route | Phone | Spec |', '|---|---|---|') + $Rows)
}

$repo = Join-Path ([IO.Path]::GetTempPath()) ("mockup-board-check-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $repo | Out-Null
try {
    Invoke-TestGit init -q -b main
    Invoke-TestGit config user.email t@example.com
    Invoke-TestGit config user.name t
    New-Item -ItemType Directory -Path (Join-Path $repo 'docs/ui/redesign'), (Join-Path $repo 'docs/ui/components/Gallery'), (Join-Path $repo 'docs/ui/components/Plain') | Out-Null
    Set-Content (Join-Path $repo 'docs/ui/components/Gallery/mockup.html') "<!-- No board: not drawn yet -->`n<!doctype html>"
    $galleryNo = '| `Gallery` | **нет доски** | [spec](../components/Gallery/spec.md) |'
    $galleryBoard = '| `Gallery` | [`GalleryEdit`](canvas/GalleryEdit.html) | [spec](../components/Gallery/spec.md) |'
    $plainNo = '| `Plain` | **нет доски** | [spec](../components/Plain/spec.md) |'
    $plainBoard = '| `Plain` | [`PlainBoard`](canvas/PlainBoard.html) | [spec](../components/Plain/spec.md) |'
    Write-IndexRow @($galleryNo, $plainNo)
    Invoke-TestGit add -A
    Invoke-TestGit commit -q -m base

    $control = Invoke-Check @('-Staged', '-Strict')
    Assert-True ($control.Code -eq 0 -and $control.Out.Trim() -eq '') 'the control: nothing staged reports nothing and exits 0'

    # The Gallery case: the row becomes a board, the mockup still says «No board».
    Write-IndexRow @($galleryBoard, $plainNo)
    Invoke-TestGit add -A
    $case = Invoke-Check @('-Staged')
    Assert-True ($case.Out -match 'docs/ui/components/Gallery/mockup\.html') 'a row flipped to a board names the mockup that still says «No board»'
    Assert-True ($case.Out -match 'Board: canvas') 'the finding says what its first line has to become'
    Assert-True ($case.Code -eq 0) 'report mode exits 0'
    $strict = Invoke-Check @('-Staged', '-Strict')
    Assert-True ($strict.Code -eq 2) '-Strict exits 2 on the finding'

    # The same change, with the mockup rewritten: nothing to say.
    Set-Content (Join-Path $repo 'docs/ui/components/Gallery/mockup.html') "<!-- Board: canvas/GalleryEdit.html -->`n<!doctype html>"
    Invoke-TestGit add -A
    $fixed = Invoke-Check @('-Staged', '-Strict')
    Assert-True ($fixed.Code -eq 0 -and $fixed.Out.Trim() -eq '') 'a mockup changed with its row is not a finding'
    Invoke-TestGit commit -q -m flipped

    # A row edit that does not move the marker.
    Write-IndexRow @(($galleryBoard -replace 'spec\]', 'the spec]'), $plainNo)
    Invoke-TestGit add -A
    $edit = Invoke-Check @('-Staged', '-Strict')
    Assert-True ($edit.Code -eq 0 -and $edit.Out.Trim() -eq '') 'a row edit that keeps its board is not a finding'
    Invoke-TestGit commit -q -m edit

    # The opposite flip: a board row goes back to «нет доски», the mockup still cites the board.
    Write-IndexRow @($galleryNo, $plainNo)
    Invoke-TestGit add -A
    $back = Invoke-Check @('-Staged', '-Strict')
    Assert-True ($back.Code -eq 2 -and $back.Out -match 'docs/ui/components/Gallery/mockup\.html' -and $back.Out -match 'No board') 'a board row back to «нет доски» names the mockup that still cites the board'
    Invoke-TestGit commit -q -m back

    # A component with no mockup: said, not a finding.
    Write-IndexRow @($galleryNo, $plainBoard)
    Invoke-TestGit add -A
    $none = Invoke-Check @('-Staged', '-Strict')
    Assert-True ($none.Code -eq 0 -and $none.Out -match 'no mockup') 'a flipped row with no mockup says so and is not a finding'
}
finally {
    if (Test-Path -LiteralPath $repo) { Get-ChildItem -LiteralPath $repo -Recurse -Force -File | ForEach-Object { $_.Attributes = 'Normal' }; Remove-Item -LiteralPath $repo -Recurse -Force -ErrorAction SilentlyContinue }
}

if ($failures -gt 0) { Write-Host "$failures failure(s)" -ForegroundColor Red; exit 1 }
Write-Host "all passed" -ForegroundColor Green
