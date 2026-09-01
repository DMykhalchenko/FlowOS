## PSScriptAnalyzer configuration for FlowOS's tracked .ps1 corpus (FlowOS#4204).
##
## Every default rule runs unless listed under ExcludeRules below, and every exclusion carries the
## reason it exists — the same discipline applied to the .editorconfig-scoped NETAnalyzers exceptions
## (see docs/process/security-scanning.md, CA2100/CA5394) and to AnalysisMode=Recommended's CA1707
## rejection: a rule is excluded only when it conflicts with a real repo convention, never to silence
## a finding that is actually a defect.
##
## Baseline measured 2026-08-19 against all 19 tracked .ps1 files (`git ls-files '*.ps1'`) with the
## full default rule set: 206 findings. Four rules accounted for 195 of them and are excluded below,
## each for a stated reason. The remaining 11 real findings in dev.ps1 and .githooks/*.ps1 (the
## priority surface per FlowOS#4204) were fixed, not suppressed — see the PR for the diff.
##
## THAT LEFT 5 FINDINGS STANDING, NOT 0, AND THE CI STEP DID NOT SAY SO FOR TEN DAYS (FlowOS#4886).
## `lint-ps1` ran against a checkout its own prune list deleted, analysed zero files and exited 0 on
## every Linux run — so nothing contradicted the arithmetic above, and it read as a closed baseline.
## The first host to mount the tree correctly (the Windows build node) reported all five at once.
## Re-measured 2026-09-01 through the step's own container, after fixing them: 15 files, 0 findings.
##
## The five were three PSUseSingularNouns and two PSUseShouldProcessForStateChangingFunctions, and
## none is excluded here — they were renamed, or the state-changing one declared SupportsShouldProcess.
## A rule is excluded only when it conflicts with a real repo convention, and "the linter noticed
## something true about four internal helpers" is not one. Mechanism and measurements: flowos-ops#1570.

@{
    Severity = @('Error', 'Warning', 'Information')

    ExcludeRules = @(
        # 142 of 206 baseline findings. Write-Host is this repo's deliberate convention for colored,
        # human-readable step/gate output in dev.ps1 and the git hooks (Invoke-Step, security/format
        # gate messages) — these are interactive console scripts, not functions whose output another
        # command consumes. Forcing Write-Output would drop the color coding these scripts rely on to
        # make a local `./dev.ps1 ci` run scannable. Same shape as CA1707's exclusion: a rule that is
        # right in general and wrong for a stated, load-bearing house convention here.
        'PSAvoidUsingWriteHost',

        # 17 of 206. .editorconfig pins `[*.{ps1,psm1,psd1}] charset = utf-8` — plain UTF-8, no BOM —
        # for this exact file set. This rule's fix would reintroduce the BOM the repo's own format gate
        # forbids (the same BOM dev.ps1's `migration` stage strips from EF output for the identical
        # reason, FlowOS#3435). Enabling it would put two repo gates in direct conflict.
        'PSUseBOMForUnicodeEncodedFile',

        # 32 of 206, Information severity. Dominated by positional `Join-Path` calls — hundreds of
        # sites across every tracked script, an established repo-wide convention — and a test helper
        # (`Assert-Equal $expected $actual $label`) called positionally by design for readability.
        # Rewriting every call site for a style-only, Information-level rule is unscoped churn with no
        # correctness benefit.
        'PSAvoidUsingPositionalParameters',

        # 3 of 206. Verified false positives, all three: the flagged parameter (dev.ps1's
        # `-Configuration`/`-Enforce`, Test-ContainerRuntimeDetection.ps1's `-Answering`) is read only
        # inside a nested scriptblock passed to `Invoke-Step -Action { ... }` or captured via
        # `.GetNewClosure()` — real usage PSScriptAnalyzer's static walk does not follow into a child
        # scriptblock. Confirmed by hand for each of the three sites before excluding.
        'PSReviewUnusedParameter'
    )
}
