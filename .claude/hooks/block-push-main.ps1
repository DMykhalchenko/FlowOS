#Requires -Version 7
# PreToolUse(PowerShell) hook — mirrors block-push-main.sh for the PowerShell tool.
# Blocks git push commands that target main or master.

$ErrorActionPreference = 'Stop'
$payload = [Console]::In.ReadToEnd()
$json    = $payload | ConvertFrom-Json
$cmd     = [string]($json.tool_input.command)

if (-not $cmd) { exit 0 }

# Inspect each shell segment separately so that `git push` and branch names that appear
# only as DATA — e.g. inside a commit message: git commit -m "...git push...main..." — are
# not mistaken for a real push. A segment counts as a push only when it STARTS with
# `git push`, and the refspec/branch checks then look at that segment alone.
# Limitation: a separator inside a quoted string is still split; acceptable for a guard.
$segments = $cmd -split '(?:&&|\|\||[;|&]|\r?\n)'
foreach ($segment in $segments) {
    $segment = $segment.TrimStart()
    if ($segment -notmatch '^git\s+push(?:\s|$)') { continue }

    # Explicit refspec targeting main/master (e.g. "git push origin main", "... +HEAD:main").
    if ($segment -match '(?:^|\s)\+?(?:[^:\s]+:)?(?:main|master)(?:\s|$)') {
        [Console]::Error.WriteLine("BLOCKED: push to protected 'main' is forbidden by FlowOS.")
        exit 2
    }

    # Bare "git push" or "git push origin" when the current branch is main/master.
    if ($segment -match '^git\s+push(?:\s*$|\s+(?:origin|--[a-z-]+)\s*$)') {
        $projectDir    = if ($env:CLAUDE_PROJECT_DIR) { $env:CLAUDE_PROJECT_DIR } else { '.' }
        $currentBranch = git -C $projectDir rev-parse --abbrev-ref HEAD 2>$null
        if ($currentBranch -match '^(main|master)$') {
            [Console]::Error.WriteLine("BLOCKED: current branch '$currentBranch' is protected. Make a PR instead of a direct push.")
            exit 2
        }
    }
}

exit 0
