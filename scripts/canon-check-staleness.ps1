#Requires -Version 7
# canon-check-staleness.ps1 — #2470: scan every Discrepancy bullet across docs/ui/**/spec.md that
# carries a `verified: <date-or-sha>` stamp AND a backtick-quoted source citation, and report
# (never fail) any whose cited file has git commits after the stamp. "The ground under this claim
# moved, re-check it" — not "the claim is false" (a script cannot know that; see docs/ui/README.md
# § "Discrepancy bullets — cite, and stamp when you do"). This is the mechanism replacing #2449/
# #2460's hand-swept sessions: run this instead of a manual sweep.
#
# Usage: ./scripts/canon-check-staleness.ps1 [-DocsRoot docs/ui]
[CmdletBinding()]
param(
    [string]$DocsRoot = (Join-Path $PSScriptRoot '..' 'docs' 'ui')
)

$repoRoot = git -C $PSScriptRoot rev-parse --show-toplevel 2>$null
if (-not $repoRoot) {
    Write-Error "Not inside a git repository."
    exit 1
}

$specFiles = Get-ChildItem -Path $DocsRoot -Filter 'spec.md' -Recurse
$staleCount = 0
$checkedCount = 0

# Matches a Discrepancies/backlog section body, then each top-level "- " bullet within it (a bullet
# continues across indented/wrapped lines until the next top-level bullet or the section ends).
$sectionPattern = '(?ms)^##\s*Discrepancies.*?$(?<body>.*?)(?=^##\s|\z)'
$bulletPattern = '(?m)^-\s.+(?:\n(?!-\s).+)*'
$stampPattern = 'verified:\s*(?<stamp>\d{4}-\d{2}-\d{2}|[0-9a-f]{7,40})'
$citationPattern = '`(?<cite>[^`]*\.(cs|razor|css)(:(?<line>\d+))?)`'

foreach ($file in $specFiles) {
    # -LiteralPath is required: route-param spec folders like docs/ui/pages/p/[slug]/spec.md have
    # literal square brackets, which -Path treats as a wildcard character class and fails to match.
    $text = Get-Content -Raw -LiteralPath $file.FullName
    $section = [regex]::Match($text, $sectionPattern)
    if (-not $section.Success) { continue }

    foreach ($bulletMatch in [regex]::Matches($section.Groups['body'].Value, $bulletPattern)) {
        $bullet = $bulletMatch.Value
        $stampMatch = [regex]::Match($bullet, $stampPattern)
        $citeMatch = [regex]::Match($bullet, $citationPattern)
        if (-not $stampMatch.Success -or -not $citeMatch.Success) { continue }

        $checkedCount++
        $stamp = $stampMatch.Groups['stamp'].Value
        $citedFile = ($citeMatch.Groups['cite'].Value -split ':')[0]

        # Resolve the cited path relative to the repo root; skip citations we can't locate (typo'd
        # path, or a symbol name rather than a real file — the guard test only requires a
        # file-shaped citation, not that it resolves, so this script is best-effort).
        $resolved = Get-ChildItem -Path $repoRoot -Recurse -Filter (Split-Path $citedFile -Leaf) -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName.Replace('\', '/').EndsWith($citedFile) } |
            Select-Object -First 1
        if (-not $resolved) { continue }

        $sinceArg = if ($stamp -match '^\d{4}-\d{2}-\d{2}$') { "--since=$stamp" } else { "$stamp..HEAD" }
        $gitArgs = if ($stamp -match '^\d{4}-\d{2}-\d{2}$') {
            @('-C', $repoRoot, 'log', '--oneline', $sinceArg, '--', $resolved.FullName)
        } else {
            @('-C', $repoRoot, 'log', '--oneline', $sinceArg, '--', $resolved.FullName)
        }
        $commits = & git @gitArgs 2>$null
        if ($LASTEXITCODE -eq 0 -and $commits) {
            $staleCount++
            $relSpec = [System.IO.Path]::GetRelativePath($repoRoot, $file.FullName).Replace('\', '/')
            Write-Host "STALE  $relSpec" -ForegroundColor Yellow
            Write-Host "       cites $citedFile (verified: $stamp) — $(@($commits).Count) commit(s) since:"
            foreach ($c in $commits) { Write-Host "         $c" }
        }
    }
}

Write-Host ""
Write-Host "$checkedCount stamped+cited bullet(s) checked, $staleCount flagged stale."
if ($staleCount -gt 0) {
    Write-Host "A flagged bullet means the cited code moved since the claim was verified — re-check it by hand; this script cannot judge whether the claim is still true." -ForegroundColor Yellow
}
exit 0
