# Quality Gates

## Purpose

Define required local and CI quality gates, including testing and coverage governance.

## Mandatory Gates

Minimum required gates:

1. restore
2. build
3. tests (relevant automated suites)
4. process guard checks for issue/PR metadata

## Developer Tooling Policy (M0)

FlowOS quality-tool chain roles:

- `.editorconfig`
  - canonical code-style and formatting baseline.
  - applies to local editors and CI checks.
- .NET SDK analyzers
  - baseline static analysis from SDK defaults.
  - enables low-noise quality feedback without heavy package rollout.
- `dotnet format whitespace --verify-no-changes`
  - formatting enforcement gate in CI.
  - catches drift before merge.
  - **whitespace only, since FlowOS#5256.** The full `dotnet format` also runs a `style` and an
    `analyzers` pass, and the `analyzers` pass was the entire cost of the step (measured on an
    8-core host, warm, `FlowOS.sln`: full 2m12s / whitespace 0m32s / style 1m22s / analyzers 2m11s).
    It was a SECOND compilation of the solution to gate on diagnostics the build had already
    computed and discarded — `EnableNETAnalyzers` + `AnalysisLevel=latest` produce them in every
    build; Debug simply did not fail on them. `ci` now builds with `-p:FlowOsStrictWarnings=true`
    instead, so the same diagnostics gate at the same threshold, counted once.
  - **One compilation, in Release (#11154).** `ci` builds the solution with `-c Release`, tests that build,
    and the publish check reuses it (`dotnet publish --no-build`, without the container's `-r linux-x64`).
    `./dev.ps1 ci -Configuration Debug` still compiles a second time for the publish check.
  - `style` went with it because nothing reaches its threshold: `dotnet format style` gates at
    `warn`, and `.editorconfig` puts IDE rules at `suggestion` with no individual `IDE####` raised.
    Raise one and this gate no longer sees it — add `-p:EnforceCodeStyleInBuild=true` to the `ci`
    build rather than restoring the pass.
  - the trade, stated because it is real: a rule can be visible to `dotnet format analyzers` and not
    to the build. `build-warning-audit.md` measured exactly one — RCS1139 — and it is
    `severity = none`, so nothing active is lost. Re-read that row before raising a format-only rule.
- optional StyleCop/Roslyn analyzer packages
  - not mandatory in M0 by default.
  - must be introduced in dedicated task/PR with noise/risk rationale.
- PSScriptAnalyzer
  - adopted (FlowOS#4204). Config: `PSScriptAnalyzerSettings.psd1`; run via `./dev.ps1 lint`.
  - blocking on the priority surface (`dev.ps1`, `.githooks/*.ps1`) unconditionally, wired into
    `./dev.ps1 ci`; advisory elsewhere (`scripts/tooling/`, `tests/Scripts/`) until that gap is
    triaged (`FLOWOS_HOOK_LINT=1` to enforce everywhere locally).
  - **has a CI step** — `lint-ps1`, its own, since flowos-ops#1285 — not folded into `lint`; the
    execution surface for every lint stage lives in `flowos-ops` (flowos-ops#1276/#1277), which is
    why a tool added to `dev.ps1` does not reach `flowos/ci` by being added here. It **ran on no pull
    request at all between 2026-08-19 and flowos-ops#1364** — wired into both executors, declared by
    every node, and dispatched by nobody, because being optional meant being left out of the list a CI
    job carries. Worth remembering as a shape: a step can be complete, supported everywhere, and still
    never run, and from the outside that is indistinguishable from a tool that runs and finds nothing.
    The step was `Optional` **because this repo's PSScriptAnalyzer baseline was not zero repo-wide** —
    the 5 findings outside the priority surface above — so its promotion was a triage question rather
    than a rollout one. It is blocking since flowos-ops#1394; what settled it is the sentence below,
    not a triage pass: the findings CI measures and the findings `./dev.ps1 lint` reports are not the
    same set. The prediction written here first — "expect its sub-check to report red once it
    starts running" — did **not** hold: on the first PR heads where it actually ran (2026-08-21) it
    passed, in 10.2s. The advisory findings above are outside what the CI step itself covers, so the
    baseline that is not zero locally is not the one CI measures. A repo without
    `PSScriptAnalyzerSettings.psd1` is skipped out loud.
- shellcheck / shfmt
  - adopted (FlowOS#4203). Formatting convention recorded in `.editorconfig` (`[*.sh]`, 2-space —
    shfmt reads it natively, no separate shfmt config file); run via `./dev.ps1 lint`.
  - unconditionally blocking, same as PSScriptAnalyzer's priority surface — there is no advisory
    tier here, since all 19 tracked `.sh` files today are `.claude/hooks/*.sh`, the guardrail layer
    that blocks process violations at author time. A quoting bug in one fails OPEN silently, the
    worst failure mode a guard has.
  - a missing tool on a build node throws rather than skipping (same reasoning as PSScriptAnalyzer's
    missing-module check) — each node running `lint`/`ci` needs `shellcheck`/`shfmt` installed once
    (`apt-get install -y shellcheck shfmt` or platform equivalent).
  - **shellcheck runs in CI** as its own `lint-sh` step (flowos-ops#1376 — true from the merge of
    flowos-ops PR #1378, which this change is ordered behind; the `.shellcheckrc` below is what makes
    that step gate rather than skip), from a pinned
    `koalaman/shellcheck-alpine:v0.10.0`, opting in on `.shellcheckrc` being committed here. Its `find`
    prunes `.claude/worktrees` **by path** while keeping `.claude/hooks` — pruning `.claude` by name, as
    the older tool steps do, would lint zero files and exit 0 on this corpus, since every tracked `.sh`
    lives there. Discovery equals `git ls-files '*.sh'` exactly, 19 = 19, and an opted-in repo that
    yields no files is refused rather than reported clean.
  - **`.shellcheckrc` sets no options, deliberately.** The defaults produce a clean baseline here
    (measured 2026-08-21 with 0.10.0: 19 files, exit 0), so relaxing anything would only widen what can
    pass. The file says "this repo is checked"; it does not negotiate. Suppress at the site with
    `# shellcheck disable=SCxxxx` **and a reason**, never repo-wide — a blanket disable is invisible from
    the file it silences.
  - **shfmt has no daemon-fleet step, and does not need one** (flowos-ops#1375, resolved 2026-09-07).
    `mvdan/shfmt`'s image carries no shell, so it can neither run an opt-in check nor prune, and its
    own file walk returns **165 files against the 19 tracked**, sweeping in `.claude/worktrees/`,
    `node_modules` and every generated root — a purpose-built image or a pinned binary fetch would
    have been needed to give it the shape the other per-tool steps use. That work was never done, and
    is moot: `.github/workflows/ci.yml` runs `./dev.ps1 ci`, whose own `Lint (shellcheck + shfmt)`
    step already scopes shfmt to `git ls-files '*.sh'` directly (dev.ps1 controls the file list, never
    `shfmt`'s own walk) and is `main`'s required blocking check. shfmt runs and blocks today; it just
    does so through the GHA path, the same resolution as stylelint/eslint (flowos-ops#1295) and the
    other four #1360 tools.
- markdownlint
  - adopted for `docs/` plus `AGENTS.md`/`CLAUDE.md`/`README.md`/`CONTRIBUTING.md` (FlowOS#4202) —
    AGENTS.md declares itself the authoritative rule source, above everything under `docs/`, so
    covering `docs/` while excluding it would check the subordinate tree and skip the one that
    outranks it. Config + baseline: `.markdownlint-cli2.jsonc`; run via `./dev.ps1 lint`.
  - unconditionally blocking, but deliberately narrow: 448 tracked `.md` files under `docs/` had zero
    prior lint coverage, so the default rule set (every style/formatting rule) would have dumped
    ~24,000 findings on day one — the config enables five rules only, chosen for catching something
    actually broken (a dead link, a missing anchor, a skipped heading level) rather than a style
    preference, and all five measured clean (454 files) before being turned on. Widening the rule set
    is a separate change, gated the same way — measure that rule's own baseline first.
  - `MD051` (link-fragments) is same-file only — `[x](other.md#section)` is not checked, even though
    this repo leans heavily on cross-file `docs/…#section` links between pages.
  - `_archive/` (retired history) was out of scope by directory layout until it was deleted outright
    in #4348 — nothing left for the config to exclude.
  - pinned as an exact `devDependency` in `package.json` (`markdownlint-cli2`) and resolved from
    `node_modules`, never a global `npm install -g` — a peer review caught the first version of this
    recommending a global install, which drifts version-to-version per host, and worse: the newest
    release (0.18.0+) requires Node >=20, so a global install on a Node 18 build node installs anyway
    (npm treats `engines` as advisory) and then dies with a raw `SyntaxError` instead of a clear
    message. Pinned to `0.17.2`, the newest release on the Node >=18 line; its two vulnerable
    transitive deps at that version (`js-yaml`, `markdown-it`) are forced to patched releases via
    `package.json`'s `overrides` rather than accepting the audit finding. `npm ci` (or
    `./dev.ps1 setup`) provisions it; a missing `node` or `node_modules` throws rather than skipping.
  - **runs in CI** as its own `lint-md` step (flowos-ops#1373 — this line is true from the merge of
    flowos-ops PR #1374, which this change is ordered behind), from
    `davidanson/markdownlint-cli2:v0.17.2` — the same `0.17.2` `package.json` pins, so the two cannot
    disagree about the rule set by construction rather than by somebody keeping two numbers in step.
  - it is the only tool step with **no prune list**, because `.markdownlint-cli2.jsonc` carries its own
    `globs`/`ignores` and is auto-discovered from the working directory: one corpus definition, shared
    with the local run. That is a MOVE, not a cure — markdownlint does not ignore `node_modules/`,
    `obj/` or `.claude/worktrees/` by default, so a config widened to `globs: ["**/*.md"]` would lint
    all of them. The narrow globs above are what keeps it safe.
  - three ways it could report green having checked nothing are refused rather than documented: a config
    the CI step accepts but the command cannot use (no `globs` → usage banner, exit 2), globs that stop
    matching (`Linting: 0 file(s)`, exit 0), and a repo that opted in under one of the six other config
    names the tool discovers.
- yamllint
  - adopted (FlowOS#4201) over every tracked `.yaml`/`.yml` file — 10 today: `compose.yaml` (what a
    deploy reads), `.sops.yaml`, `.hadolint.yaml` (FlowOS#4200), `.github/dependabot.yml`, the five
    GitHub issue-template forms, and `.yamllint.yml` itself, none checked by anything before this.
    Config + baseline: `.yamllint.yml`; run via `./dev.ps1 lint`.
  - unconditionally blocking, no advisory tier — same reasoning as shellcheck/shfmt: the whole
    tracked surface IS the priority surface. Run with `--strict` (Zenbook, PR review #4246): without
    it yamllint exits 0 on every warning-level default rule (`truthy`, `comments`,
    `comments-indentation`, `document-start`), so a real finding would print and the step would still
    report green two lines under it — measured to cost nothing, `--strict` over the current 10-file
    corpus still exits 0.
  - two of yamllint's defaults are relaxed to match the corpus's own established style rather than
    rewriting it: `line-length` (default max 80, raised to 220 — the longest tracked line is 213,
    a single-scalar GitHub issue-form string that cannot be wrapped without breaking the rendered
    form) and `document-start` (none of the 10 files opens with `---`, and none needs one — each is a
    single-document file read by one tool, not a multi-document stream; this exclusion was never
    load-bearing for the exit code on its own, since document-start is warning-level — `--strict` is
    what makes it matter, and it stays off to keep the step's own output free of a convention this
    corpus never uses). Every other default rule stays on; `empty-lines` caught a real defect (a
    redundant trailing blank line in five of the nine non-config files), fixed rather than excluded.
  - `actionlint` is not part of this gate. The workflows in `.github/workflows` are covered by yamllint and by
    `WorkflowActionsAllowlistGuardTests` (every action listed and pinned to a commit); none of them deploys.
  - installed via `pipx install yamllint` (also works via `apt-get install -y yamllint` / `pip
    install yamllint`), not pinned via a repo-local manifest — there is no Python `devDependency`
    equivalent here the way `package.json` pins the Node-based linters. pipx over a bare `pip
    install --user` because the latter refuses outright on a PEP 668 "externally managed" host
    (Debian 12+/Ubuntu 23.10+, both `flowos-dev-host` and `zenbook`) without `--break-system-packages`
    — not a flag a setup script should pass on a user's behalf. `./dev.ps1 setup` provisions it (the
    one Python tool in that step, alongside the npm/dotnet-tool/gitleaks provisioning already there);
    a missing tool throws rather than skipping, same as shellcheck/shfmt/PSScriptAnalyzer above.
  - **runs in CI** as its own `lint-yaml` step (flowos-ops#1361) — the first of the five tools that
    gated locally only (flowos-ops#1360 measures that gap). "Has a step" was not the same as "runs",
    and the gap between them lasted two days: until flowos-ops#1364, an optional step was wired into
    both executors, declared by every node, and **dispatched by nobody**, which is how `lint-ps1` ran
    on zero pull requests. Observed running 2026-08-21 on two PR heads, once both CI nodes updated.
  - **an out-of-date node did NOT skip an unknown optional step — it failed the job** (measured: run
    `f5d9d898`, `unknown step 'lint-yaml'`, exit 1, every later step `unreported`). The exemption meant
    to cover this asked the *node's own binary* whether a step was optional, so a step added after that
    binary was built was unknown and unclassifiable. flowos-ops#1369 fixed it by putting the optional
    set on the JOB, and the fix lives in the NODE's binary — so it applied only once the fleet itself
    carried #1369, which cost one more update than it looked (measured again on `lint-md`, run
    `c151ccc8`, which took `secrets`, `build` and `test` down with it).

    Read that exemption narrowly now: it only ever covered an *optional* step, and since
    flowos-ops#1394 no `lint-*` step is optional. Adding a **required** step still means updating the
    fleet first — an undeclared required step makes a node ineligible and leaves runs queued and
    unclaimed rather than red.
  - it runs `yamllint -c .yamllint.yml --strict`, the same rule set as the local run, from
    `python:3.12-alpine` with a pinned
    `pip install yamllint==1.33.0`: 1.33.0 is the version this baseline was measured with, and the
    one community image publishes `latest` only, which would let CI gain rules on a Tuesday and
    disagree with a developer's green.
  - `.yamllint.yml` **is** the opt-in — a repo without one is skipped out loud, the same mechanism
    `.hadolint.yaml` gives `lint`. The CI step's file discovery is a pruned `find`, not
    `git ls-files` (no git in the tool image), and its denylist carries `.flowos-tooling`/`.tmp`/
    `bin`/`obj` on top of the usual ones **because `lint` runs after `restore`**: measured on a
    checkout, `git ls-files` finds 10 YAML files and an unpruned walk finds 12, the extra two being a
    vendored Playwright `protocol.yml` in the NuGet cache.
  - the CI step was `Optional` as a rollout stage only, for a different reason than `lint-ps1` above:
    this baseline **is** zero. Its precondition was an updated node fleet, not a triage, and it is
    blocking since flowos-ops#1394.
- ruff (lint + format)
  - adopted (FlowOS#4205) over every tracked `.py` file — 31 today, all under `.claude/hooks/`, the
    Python cores that hold the actual logic of every guardrail (the `.sh`/`.ps1` wrappers only
    forward stdin to them, deliberately, so there is one source of truth). Fifteen already carry
    their own subprocess-driven test suites; this is the missing static layer. Config + baseline:
    `.ruff.toml`; run via `./dev.ps1 lint`.
  - unconditionally blocking, no advisory tier — same reasoning as shellcheck/shfmt/yamllint: the
    whole tracked `.py` surface IS the priority surface, and a quoting/logic bug in a guard fails
    open silently, the worst failure mode a guard has. Two checks, in order: `ruff format --check`
    (deterministic formatting) then `ruff check` (lint) — a file the formatter would still rewrite
    is reported as a formatting finding, not folded into the lint output where the fix isn't "run
    the formatter."
  - rule selection is the flake8-equivalent core (`E`/`W` pycodestyle, `F` pyflakes) plus `I`
    (isort) — deterministic, low-noise, every finding in the baseline was real. No opinionated
    extras (`B`, `PL*`, `TRY*`, ...): `BLE001` (no bare `except Exception`) was measured and
    rejected specifically, because most of these hooks catch broad `Exception` on purpose to fail
    open (`CLAUDE.md` → *Guardrail Hooks*), so flagging it would ask 15+ files to abandon the
    fail-open design the hooks exist to have.
  - the formatter's line-length is ruff's own default (88); `E501` (line-too-long) is held at the
    corpus's own measured max (230, a prose comment) rather than 88 — same split as yamllint's
    line-length relaxation, because `ruff format` never rewraps comment text, so holding `E501` at
    88 would flag ~870 lines of deliberately long explanatory comments the formatter can never fix.
    Full reasoning for both numbers is in `.ruff.toml`.
  - baseline measured 2026-08-20: formatting reached fixed-point in one pass (31 files
    reformatted); lint found 5 real findings (a `lambda` assigned to a name instead of a `def`, two
    imports placed mid-file for no functional reason, two files whose imports weren't
    isort-ordered) — all fixed, none excluded. All 15 `.test.py` suites re-run and green after both
    passes, verifying the fixes are style-only, not behavioural.
  - installed via `pipx install ruff`, not pinned via a repo-local manifest — same reasoning as
    yamllint: no Python `devDependency` equivalent here. `./dev.ps1 setup` provisions it; a missing
    tool throws rather than skipping.
  - **local stays unpinned while CI pins, deliberately** (FlowOS#4307). The two could disagree, and
    a CI red a developer's local run never shows is the failure that teaches everyone lint reds are
    noise — so this is a stated trade, not an oversight: there is no manifest here to hold the pin,
    and a second copy of the version in `dev.ps1` would drift from the CI constant silently. What
    makes it tolerable today is a measurement, not optimism — 0.16.2, 0.16.3 and 0.16.4 return
    identical verdicts on this corpus. Revisit at the first disagreement, by pinning
    `pipx install ruff==<the CI version>`; the CI pin is the version of record either way.
  - **runs in CI** as its own `lint-py` step (flowos-ops#1366), `python:3.12-alpine` + a pinned
    `ruff==0.16.4`, opting in on `.ruff.toml` being committed. It shipped **Optional** for two reasons
    rather than one — the fleet-update window every new step has, *and* the baseline below — and both
    are settled: it is blocking since flowos-ops#1394. Its `find` prunes `.claude/worktrees` **by path** while
    keeping `.claude/hooks` — the earlier tools' prune list drops `.claude` wholesale, which on this
    corpus would lint zero files and exit 0.
  - **the baseline drifted once, and only CI would have caught it** (FlowOS#4307): two files were
    left unformatted by flowos-ops#1323 on 2026-08-21, one day after the pass that reported a fixed
    point, because `./dev.ps1 lint` runs only when somebody remembers to run it. Every one of the 9
    sites was code well under 88 with a *trailing comment* pushing the line over. Widening
    `line-length` is not the cheap fix it looks like — measured, `--line-length 100` reformats 26 of
    31 files — so the comments moved onto their own lines instead. Full numbers in `.ruff.toml`.
- stylelint / eslint
  - adopted (FlowOS#4206) over the Web static assets — 136 tracked `.css` (133 scoped `.razor.css`
    plus `wwwroot/css/{app,radzen-theme}.css` and the Telegram Mini App sheet) and 32 `.js`. Configs:
    `stylelint.config.js`, `eslint.config.js`; run via `./dev.ps1 lint`, wired into `./dev.ps1 ci`.
  - unconditionally blocking, no advisory tier — the whole surface is shipped to a browser.
  - pinned as exact `devDependencies` in `package.json` and resolved from `node_modules`, never from
    `PATH`: the distro `eslint` on one build host is 6.4.0, four majors behind this config format, so
    a `PATH` lookup lints with a different tool per machine. `npm ci` (or `./dev.ps1 setup`)
    provisions them; a missing `node` or `node_modules` throws rather than skipping.
  - **scope: form, never token values.** The canon (`docs/ui/component-canon.md`, `page-canon.md`)
    and the docs/ui token-fidelity guards stay the authority on which token a surface may use and
    what it is worth. stylelint's job stops at whether the file parses and the selector can match.
    Sixteen rules are off — thirteen stylistic/notation, three real-but-deferred — each with its reason
    stated in `stylelint.config.js`; `no-descending-specificity` is deferred to FlowOS#4238.
  - the `.claude/skills/verify` CDP harness is scoped separately from `wwwroot` in `eslint.config.js`
    because its runtime genuinely differs (node CommonJS, and it carries browser snippets inside
    `pg.evaluate()` callbacks) — not to hold dev tooling to a lower standard: it runs the same rules.
  - **runs in CI, blocking, since FlowOS#4918/#4951 (2026-09-02).** flowos-ops#1295 asked for a
    daemon-fleet `lint` step carrying an image with this repo's pinned devDependencies (a stock
    stylelint image has no `stylelint-config-standard`, a stock eslint image no `@eslint/js`/
    `globals` — measured cost for that route: stylelint 3.9s, eslint 1.4s over the full corpus). That
    route was never built: `.github/workflows/ci.yml` runs `./dev.ps1 ci` — the same entry point,
    stylelint/eslint step included — on a GitHub-hosted runner with `npm ci` provisioning the pinned
    packages directly, no custom image needed. `main`'s branch protection requires that workflow's
    `ci` check (not the daemon's `flowos/ci`, paused with the fleet — see the topology note below),
    so a stylelint/eslint finding already blocks a merge the same way any other `dev.ps1 ci` failure
    does. The one-step-per-tool-vs-one-image fork flowos-ops#1276 left open is moot as a result: there
    is no daemon-fleet step to design at all while GHA is the sole CI executor.
- local `dev.ps1` stages
  - developer-facing entrypoints for restore/build/test/coverage.
- git hooks
  - fast local feedback (pre-commit/pre-push) with same environment model as `dev.ps1`.
  - context index is maintained by the `flowos` daemon (`flowos sync`) AND rebuilt on every commit by the pre-commit hook (`.githooks/pre-commit.ps1` calls `flowos context rebuild`).
  - network-dependent issue/PR metadata checks run through `flowos audit` / `flowos pr validate` only when explicitly opted in.
- `flowos-ops` daemon pipeline
  - reports the `flowos/ci` status check, but **not the authoritative merge gate since
    FlowOS#4918/#4951 (2026-09-02)**: the build-node fleet is paused, so this check queues without
    resolving, and `main`'s branch protection requires `.github/workflows/ci.yml`'s `ci` check
    instead. The stage map and per-tool reasoning below still describe this pipeline's own mechanics
    accurately; only "authoritative" is stale — read AGENTS.md's *GitHub access* section for the live
    topology before citing this as the merge gate.
  - **the stage map, measured on run `2cc2865c` (`main`, 2026-08-22)** — `restore → audit → format →
    lint → lint-ps1 → lint-yaml → lint-py → lint-md → lint-sh → secrets → build → test`, plus
    `coverage` on the default branch only. Every non-.NET linter FlowOS#4199 adopted runs **ahead of
    `build`**, which is the whole point of the ordering: a yaml or shell drift must not cost a full
    build+test first.
  - **committing the config opts in; the FLEET is what makes the step run** (measured 2026-08-22,
    FlowOS#4199). `lint-sh` reported `skipped` at 0 ms on a sha that carries `.shellcheckrc` — the
    container's own opt-in guard exits 0 and would report `passed`, so 0 ms meant the runner never
    invoked it. Cause: the step landed in ops at `4f98e1b` (23:43) while both CI nodes ran CLI
    `6ecd5f4` (23:18), so neither declared it and the daemon skipped it as optional. One commit,
    three executors, varying only the binary:

    | commit | node binary | `lint-sh` | run |
    |---|---|---|---|
    | `d6962bb8` (clean) | updated | `passed` 2965 ms | green |
    | `8f273d12` (planted SC2164+SC2086) | old `6ecd5f4` | `skipped` 0 ms | **green** |
    | `8f273d12` | updated | `failed` exit 123, both lines named | green — see below |

    The middle row is the one to keep: a green `flowos/ci` on a commit the gate should refuse. A step
    reaches `flowos/ci` from the **node binary**, not from this repo, so a config merge and a fleet
    update are two separate events and only the second one arms the gate (flowos-ops#1369, one step
    on).
  - **every `lint-*` step BLOCKS in CI** since flowos-ops#1394 — `lint-ps1`, `lint-yaml`, `lint-py`,
    `lint-md` and `lint-sh` are in `CiSteps.Default`, so a non-zero exit fails the run and the merge
    gate refuses it. A green `flowos/ci` now means the linters passed.

    **It did not, for the first days each of them existed, and the difference was invisible.** All
    five shipped in `PipelineSteps.Optional`, where a non-zero exit is *reported and does not fail
    the run* — measured, not theorised: on run `fd1e7e25` `lint-sh` exited 123 and named both
    violating lines, the run reported `passed`, and the chat posted a green tick. So a green
    `flowos/ci` from before that promotion means "no `lint-*` step blocked it", which is a weaker
    claim than it looks, and the "unconditionally blocking, no advisory tier" wording on the tool
    bullets above described only the **local** `./dev.ps1 lint` gate.

    Optional was the deliberate rollout state, and each step carried a written promotion condition
    (flowos-ops#1285, #1361, #1366, #1373, #1376) rather than a someday: *promote once every node
    declares the name and the repo's baseline is genuinely zero.* Both were measured met on
    2026-08-22 — every CI-serving node declares all five, and FlowOS run `4d4b5e93` (head
    `163bf660`) took all five to exit 0 against real corpora. `flowos-ops` itself commits none of the
    five opt-in config files, so the same promotion leaves that repo's steps skipping out loud rather
    than turning its PRs red; opting it in is a separate decision per tool (flowos-ops#1377 for
    `.shellcheckrc` there).

    **A required step raises the fleet cost that Optional was dodging** — a required step whose name
    a node's binary does not declare makes that node ineligible, and runs sit QUEUED AND UNCLAIMED
    rather than red. That is the failure mode to recognise now: an unclaimed run after a node
    rollback or a fresh node is a step-declaration problem, not a CI problem.
  - **there is deliberately NO `analyze` stage**, though flowos-ops#1276 planned one for the
    after-build checks, and neither of its two intended tenants stayed under it once measured.
    `audit` (FlowOS#4209) is decided by `restore` — a NuGet advisory needs no build — so it sits
    immediately after it instead. The image scan (FlowOS#4210) runs against the **published image at
    deploy time**, not against a CI working tree, so it is a deploy-side step and not a CI one. What
    is left for an `analyze` stage today is nothing, and a declared step that runs nothing always
    passes: a step that cannot fail is indistinguishable from one that works. It stays absent until
    a check genuinely needs built output.
  - stylelint and eslint run and block via `.github/workflows/ci.yml`'s `./dev.ps1 ci`, not as a
    daemon-fleet stage — see the stylelint/eslint entry above (flowos-ops#1295, resolved 2026-09-07).

Repository baseline defaults:

- `Directory.Build.props` centralizes:
  - `<Nullable>enable</Nullable>`
  - `<EnableNETAnalyzers>true</EnableNETAnalyzers>`
  - `<AnalysisLevel>latest</AnalysisLevel>`
  - `<LangVersion>latest</LangVersion>`
  - `<TreatWarningsAsErrors>false</TreatWarningsAsErrors>` during M0 stabilization.
- `.editorconfig` centralizes style/analyzer severity defaults and keeps M0 low-noise without hiding correctness-risk warnings.
  - Line-ending/final-newline normalization is deferred to dedicated cleanup work to avoid noisy repository-wide churn in M0.

## Testing Gate Expectations

- Testing policy source: `docs/architecture/testing-strategy.md`.
- Critical tenant-scoped changes require tenant isolation test evidence.
- Invariant/event/command-query-sensitive changes require targeted tests.
- Regression-sensitive fixes require regression test decision/evidence.
- Tenant isolation enforcement gate (`#98`) must be visible in local/CI runs:
  - architecture tenancy tests execute via solution test runs;
  - architecture tenancy tests currently include:
    - `TenantScopeGuardTests`
    - `TenantIsolationEnforcementTests`
  - `./dev.ps1 test` and `./dev.ps1 ci` are required evidence commands for tenant-safety changes.
- Architecture dependency enforcement gate (`#101`) must be visible in local/CI runs:
  - architecture dependency tests execute via solution test runs;
  - current baseline: `ProjectDependencyRulesTests`;
  - `./dev.ps1 test` and `./dev.ps1 ci` are required evidence commands for module-boundary-sensitive changes.
- Wall-clock ratchet (`#8541`, epic `#8540`): `WallClockReadGuardTests` counts direct `DateTime`/`DateTimeOffset` `.UtcNow`/`.Now`/`.Today` reads per file in `src/**` and `tests/**` against `tests/Architecture/FlowOS.Tests.Architecture/WallClockReadBaseline.txt`.
  - A test or component that reads the real clock passes today and fails when the clock moves (measured under libfaketime: green at today's hours, red at later dates and at a DST edge). Inject `TimeProvider` (`FakeTimeProvider` in a test) or `StudioTime`.
  - `[TIME-003]`: a file gained a read, or a new file has one. Fix the read; a deliberate one is a hand edit of the baseline that the review sees.
  - The same rule is also held **when the file is edited** (`flowos-edit-guard`, flowos-ops#2888) and **when it is committed** (`scripts/tooling/wall-clock-read-check.ps1`); all three read one detector and one file mask (`scope:` / `skip:`) from `WallClockReadDetector.txt`, and `.claude/rules/time-and-clocks.md` carries the remedy to the author.
  - `[TIME-004]`: a file lost reads, so the baseline is higher than the code. Lower it with `FLOWOS_UPDATE_CLOCK_BASELINE=1 dotnet test tests/Architecture/FlowOS.Tests.Architecture --filter WallClockRead`; that run refuses to raise a count.
  - The baseline only shrinks. Concurrent cleanups touching the same file will conflict on its line; take the lower number.
  - What the guard does not see: counts are per file, so removing one read and adding another in the same file passes; a read inside a `/* */` block comment is counted (only `//` lines are skipped); a read through an alias or `using static` is missed. Shifted-clock runs (epic `#8540`) are the net for those.
- List-read order ratchet (`#11449`): `ListReadOrderGuardTests` counts, per file under `src/Modules/**/*Infrastructure*` and `src/Web/**`, the `ToListAsync`/`ToArrayAsync` reads whose statement has no `OrderBy`/`ThenBy` (either direction), against `tests/Architecture/FlowOS.Tests.Architecture/ListReadOrderBaseline.txt`. A query without an order returns whatever the database returns, which is how the event list of a manual booking came back out of order (#11448); `docs/ui/redesign/list-order-audit.md` classifies the reads and names the layer that fixes each list a person sees.
  - `[ORDER-001]`: a file gained an unordered list read, or a new file has one. State the order: `.OrderBy(<the key the person reads>).ThenBy(x => x.Id)` before `Skip/Take` and `ToListAsync` (a paged list on a non-unique key drops or repeats rows). When the rows are not a list a person reads (a worker's batch, a set the caller folds into a dictionary, a count), write `// order-free: <why>` inside the statement. An order on the primary key counts for the guard; whether it is the key the person reads is the audit's question.
  - `[ORDER-002]`: a file lost unordered reads, so the baseline is higher than the code. Lower it with `FLOWOS_UPDATE_LIST_ORDER_BASELINE=1 dotnet test tests/Architecture/FlowOS.Tests.Architecture --filter ListReadOrder`; that run refuses to raise a count.
  - **The review rule that goes with it:** a PR that adds a read of a list a person sees says in its body, or in the test it adds, which order the person reads and shows the test going red when the `OrderBy` is removed; a test that feeds a fake already-ordered input pins nothing. The `/me/feed` switch (`FeedPage.razor`) sets each cell's order after the source returns, so a change of a feed source's order is not a change of what the person sees until that chain says so.

## Coverage Governance

Coverage is tracked in two modes:

- advisory (warn and report trend);
- blocking (enforced minimum threshold).

Default rollout:

- start advisory while baseline stabilizes;
- promote to blocking when coverage collection is reliable and agreed.

When blocking thresholds are not active, PRs still must provide test evidence.

Current policy: see `docs/architecture/testing-strategy.md` — Coverage Threshold Policy.

- M0 baseline: 59.5% aggregate (measured 2026-06-02).
- M1 advisory target: ≥ 65% aggregate; per-module floor ≥ 50%.
- Blocking promotion requires explicit decision after two stable CI runs at target.

Coverage workflow baseline:

- Local: `./dev.ps1 coverage` (build + tests + coverage collection).
- CI (#12611, E): `./dev.ps1 ci` collects coverage (`coverlet.MTP`) with its `trx` reports on every run, as one
  Cobertura file per test assembly under `artifacts/coverage`.
  - **Upload:** `ci.yml` sends the files of a full-scope run to Codecov. A light run skips the integration
    suites, so its figure is never uploaded.
  - **Token:** the upload token is used only on a push to `main`. A pull request uploads without one:
    Codecov always accepts that from a fork, but from a branch of this repository only while its
    «Global Upload Token» setting says not required.
  - **Failure:** a failed upload does not fail `ci`.
  - **History:** coverage was off in `ci` from 2026-09-02 (#4942) until #12611, at the owner's request
    while red checks were investigated.
  - **Baseline by module:** measured from the nightly run of 2026-12-11 (all suites), below.
- Nightly (#11149): `./dev.ps1 nightly`, run by `.github/workflows/nightly.yml` at 01:30 UTC and on `workflow_dispatch` — every suite including the
  container-backed ones, with coverage, and `coverage.line` (and `coverage.branch` when known) in the `ci-summary` artifact. Not a required check and no
  threshold. A night with no merged coverage report fails the run, so «not measured» never reads as a green; the ingest into the badge and the line in
  the `ci` topic are flowos-ops#3067.

### Coverage by module, 2026-12-11 (#12611)

This is the baseline from the nightly run of 2026-12-11, which runs every suite. Each row sums the line and branch
counts of a module's assemblies (Domain, Application, Infrastructure) from the merged Cobertura report;
test assemblies are excluded.

- **Migrations:** EF migrations are 365,124 of the 544,108 lines and are 99.0 % covered, because the
  container suites execute them. Without them the total is **85.5 %** (178,984 lines) and Platform
  93.2 % (10,147 lines; 94.6 % of Platform's lines are migrations). `.github/codecov.yml` ignores
  `**/Migrations/**`, so the Codecov badge reports the figure without them. The rows below and the
  daemon's badge include migrations.
- **Web:** has the lowest line coverage and the most code outside Platform.
- **Compliance:** its 50 % branch figure is over few branches.

| Module | Line % | Branch % | Coverable lines |
|---|---:|---:|---:|
| Web | 81.3 | 77.8 | 113654 |
| Media | 92.3 | 79.7 | 284 |
| ContentHub | 93.4 | 72.3 | 5569 |
| Gamification | 94.1 | 87.6 | 4876 |
| Telegram | 94.6 | 73.9 | 10330 |
| LearningPaths | 94.6 | 88.9 | 5867 |
| Messenger | 94.6 | 77.9 | 5227 |
| CRM | 96.1 | 90.3 | 4950 |
| Compliance | 96.3 | 50.0 | 700 |
| Shop | 96.6 | 88.8 | 1774 |
| Attendance | 97.1 | 86.8 | 9326 |
| Notifications | 97.2 | 91.0 | 12637 |
| Booking | 97.2 | 90.1 | 13042 |
| Conversations | 97.3 | 89.6 | 6208 |
| Relationships | 97.3 | 89.6 | 22180 |
| Practitioner | 97.3 | 83.4 | 24333 |
| Integrations | 97.5 | 87.4 | 9844 |
| Scheduling | 97.6 | 87.1 | 38728 |
| Payments | 97.7 | 86.3 | 35464 |
| BuildingBlocks | 97.7 | 89.6 | 4491 |
| Memberships | 98.1 | 92.4 | 14599 |
| Leasing | 98.3 | 90.5 | 11439 |
| Platform | 99.4 | 86.3 | 188586 |
| **Total** | **94.6** | **80.0** | 544108 |

### Where the numbers actually surface (FlowOS#4211)

The three bullets that used to sit here described a world this repository does not have — "uploaded
artifacts", "CI job summary", "14 days retention" are GitHub Actions vocabulary, and **there are no
GitHub Actions here**: CI is the `flowos` daemon posting a `flowos/ci` commit status. Nobody could
have followed those instructions, and for as long as they stood, nobody could find a coverage report
either. What exists:

| Surface | Where |
|---|---|
| Browsable per-file HTML report, per commit | `https://flowos-ops.mykhalchenko.org/coverage/DMykhalchenko/FlowOS/<sha>/` |
| The same, newest measured commit | `…/coverage/DMykhalchenko/FlowOS/latest/` |
| Scan-step verdicts of one run | `…/scan/<runId>` |
| README badges | `…/badge/DMykhalchenko/FlowOS/<metric>.json`, rendered through shields.io; each is the newest verdict on `main` of the daemon's own pipeline run or of the stored GitHub Actions `ci` summary ([flowos-ops#2787](https://github.com/DMykhalchenko/flowos-ops/issues/2787)) |
| A line per merge, with the number, the delta and the link | the `#ci` Telegram topic |

Retention is `Coverage:RetentionDays` / `Coverage:KeepPerRepo` on the daemon (30 days / 8 reports per
repo, whichever bites first; the newest is never dropped). `coverage` and `lint` (Dockerfiles) are measured by
the daemon's own pipeline run only; the Actions summary carries neither, so they stay `not measured` while no build
node runs. A badge whose newest reading is older than
48 hours reports `stale <age>` rather than the last known value — see the README's *Quality Signals*
for what each badge measures and why grey is not a pass. The endpoint contract is
[flowos-ops#1325](https://github.com/DMykhalchenko/flowos-ops/issues/1325).

## E2E Suite Gate (`Category=RequiresE2E`)

`RequiresE2E` is excluded from every local/CI gate above (`./dev.ps1 fast`, `ci`, `integration`) and
from the `flowos/ci` daemon pipeline — live-browser, two-actor flows are structurally unsuited to a
per-push gate (flaky against a shared staging DB, slow, needs a signed-in HOST account). #3390 fixed
the suite to report honestly (skip what it cannot run, fail on real defects) instead of silently
passing; #3394 closes the remaining gap — a suite that is correct and unobserved is the same outcome
as one that is green and wrong.

- **Trigger**: a daily scheduled run (`E2EStagingScheduler` in the `flowos-ops` daemon,
  [flowos-ops#869](https://github.com/DMykhalchenko/flowos-ops/pull/869)), gated behind
  `E2E:ScheduleEnabled` (default off until the environment below is provisioned) — not a PR-gating
  run. Rationale: the cheap option (scheduled + reported) closes the observability gap without
  blocking every PR on a live-browser suite; see #3394 for the full decision. It runs a plain
  `ssh <host> "bash -s"` round-trip (credentials piped over stdin, never argv) rather than going
  through the `deploy-staging` job-dispatch/`PipelineRunner` path — that reporter assumes every job
  has an owning commit/PR to post a GitHub status against, which a nightly probe doesn't have.
- **Also on a runner (#11439, owner 25.11):** `.github/workflows/e2e.yml` (weekly cron + `workflow_dispatch`, no
  required status) runs `./dev.ps1 e2e` against a SELF-CONTAINED stack on the runner — `compose.yaml` plus
  `compose.e2e.yaml` (the `demo` seed profile), the studio host `flow.kyiv@demo.flowos.ua` of that seed. It needs no staging, no
  secret and no Cloudflare Access, so nothing here has to be provisioned. `dev.ps1 e2e` FAILS when no test executed (the suite
  skips what it cannot run), so a run that measured nothing is red, never green. Measured 2026-11-25 (run 45618199183): 16 min 33 s
  wall, 664 s of tests, 68 executed. The runner installs Chromium AND WebKit, because the IPhone and IPad profiles launch WebKit
  (#11461). A hung test is killed after 5 min by `--hangdump-timeout` and named (#11453, #11458); the workflow then reads the hang dump on the runner (`dotnet-dump`: every thread's stack and every pending async state machine) into `artifacts/e2e-results/hang-stacks.txt`. The help capture (`HelpArticleCaptureTests`) is NOT part of this suite: it is its own run against a stand (`docs/help/README.md`), and inside the suite it photographed silently past the hang timeout, so every run ended «Test Run Aborted» (#11452). A demo-seed scenario that
  failed at boot is named in `artifacts/e2e-results/seed-failures.txt`, and the whole web log is kept (#11470). The stack runs the release flags staging runs (`appsettings.Staging.json` → a compose override under `.tmp/`,
  #11452), because the boards, the help articles and the tests describe staging; a flag that is off in staging is off here too.
  The result
  reaches the `ci` topic as `ci.scheduled_result` (the ci-summary ingest), and the triage of its failures lives on #11452. The
  schedule is the owner's to tighten. The staging run below stays the one that needs the credentials.
- **Environment**: staging (`E2E:BaseUrl`), executed via SSH (`E2E:SshHost`) on a host with the
  product checkout (`E2E:WorkingDir`) and Playwright browsers — the daemon's own runtime host (the
  VPS) does not have those.
- **Visibility**: pass/fail/skip summary (parsed from `dotnet test`'s summary line) posted to the
  team chat (Slack, `flowos msg watch`), the same channel every deploy/CI alert already uses — no
  dashboard, no separate polling.
- **Required credentials/host deps** (provisioned by an operator, not by the daemon):
  - `E2E:Email` / `E2E:Password` (secrets `E2E_STAGING_EMAIL` / `E2E_STAGING_PASSWORD` in
    `secrets/ops.sops.env`) — any signed-in account works (`AuthHelper` only signs in, it has no role
    requirement itself), but the `/admin/*` scenarios need a **HOST-role** account specifically, so
    the provisioned account should be HOST. See `flowos-ops/docs/runbooks/deploy-and-secrets.md`.
  - The account must exist on whatever environment `E2E:BaseUrl` points at — staging runs the
    reference profile, not the `demo` seed profile, so this is a real provisioned account, not one of
    the `demo-s1`…`demo-s8` scenario logins.
  - WebKit cannot launch on the current dev host (missing `libavif16`) — this surfaces as an honest
    per-browser skip (#3390), not a suite failure; installing the missing system library on the host
    that runs the scheduled job is optional, not blocking, for this gate to be useful.

## Tests on an Android device (#11848)

`tests/Device/FlowOS.Tests.Device.Android` runs inside an app of its own on a phone or an emulator. It holds only what the unit tests of the shell
(`tests/Unit/FlowOS.Tests.Unit.App`) cannot show, because they put a dictionary in place of the device: the Android Keystore behind `SecureStorage`, and `Preferences`.

- It runs in no gate and is not in `FlowOS.sln`: it needs the workload `maui-android`, the Android SDK, a JDK and a device. The weekly build of the app (below) compiles the app, not these tests.
- It is MSTest, not xUnit: the SDK's `androidtest` template runs MSTest inside the Android instrumentation.
- Its package id is `ua.in.flowos.app.devicetests`, so a run never touches the installed app or its data. Remove it with `adb uninstall ua.in.flowos.app.devicetests`.

With USB debugging allowed on the phone (`adb devices` prints the serial), from the project's folder:

```bash
ANDROID_HOME=<sdk> JAVA_HOME=<jdk> dotnet test --project FlowOS.Tests.Device.Android.csproj --device <serial>
```

iOS has no such project: the shell has no iOS target until the owner decides it (DEC-438, В4).

### The Android build (#11875)

`.github/workflows/android.yml` builds `src/App/FlowOS.App` in Release. It runs on a pull request and on a push to `main` that change `src/App/**`, `src/Client/**` or the workflow, every Sunday at
11:30 UTC, and on `workflow_dispatch`. The weekly run is the one that finds a change of the UI library that breaks the app. It is not a required check: it does not hold a merge.

- A warning fails it: a Release build of the app turns warnings into errors (`src/App/Directory.Build.props`, with the solution's Roslynator rules; owner 2026-12-30). A local Debug build only prints them;
  `-p:FlowOsStrictWarnings=true` makes it as strict.
- The app is outside `FlowOS.sln`, so no other run compiles it.
- The run page shows the size of the APK and of the App Bundle; both files are in the artifact `flowos-android` for 14 days. A run that left no file fails.
- `workflow_dispatch` on `main` with `store` on gives the bundle for Google Play instead: the App Bundle alone, signed with the upload key, with push, under the number of the run (#13846,
  `docs/product/store/google-play/release.md`). The points below are about the ordinary runs.
- Both files carry a debug key made on the runner. They are not for a store, and an APK of one run does not install over an APK of another: uninstall the old one first.
- Push is off in these builds: `google-services.json` is not in the repository.
- The cold start is not measured there: a runner has no phone.

### Signing in from the shell on a phone (#13812)

A debug build can talk to a stand instead of the product's host. The stand must list the client `flowos-shell-android` with the redirect
`https://flowos.in.ua/app-link/callback` in `FirstPartyAuth:Clients`: `appsettings.Staging.json` does, a local server takes it from the environment. In `src/App/FlowOS.App`:

```bash
dotnet build -c Debug -p:EmbedAssembliesIntoApk=true -p:FlowOsShellHost=http://localhost:5000 -p:AndroidSdkDirectory=<sdk> -p:JavaSdkDirectory=<jdk>
adb reverse tcp:5000 tcp:5000
adb shell pm set-app-link --user 0 ua.in.flowos.app always
```

- `FlowOsShellHost` and plain http exist in a Debug build only; a Release build ignores the property.
- Staging is behind Cloudflare Access. The browser can pass it, the app's own requests cannot, so reach staging through a loopback tunnel to its web container and point `adb reverse` at that.
- `set-app-link` stands in for the file Android would have verified. Without either, Android 10 opens the answer in the browser as an ordinary page and the app never gets the code (measured
  on a Galaxy S9). Put it back afterwards with `ask`: while it says `always`, every `flowos.in.ua` link on that phone opens in the app.
- The real file is `/.well-known/assetlinks.json`, written from `FirstPartyAuth:AndroidApps` (package name and SHA-256 of the signing certificate) and absent while nothing is listed.
  A release certificate is listed there once the app has one (В5). Never list a debug certificate on production.

## CI change scope (flowos-ops#2537, A1)

`ci` is main's required check, so it must start and report for every pull request — a workflow-level
`paths-ignore` would leave a documentation-only PR waiting forever for a status that never comes. What
varies is how much of `./dev.ps1 ci` a change needs, decided by `scripts/tooling/ci-scope.ps1` and passed
as `-ChangeScope`:

- **`none`** (flowos-ops#2878) — every changed path is a living-rules file, `.claude/rules/learned-*.md`
  (flowos-ops#2875): read by an agent at session start, never by code. Runs only the linters and the secret
  scan (35 s measured); skips restore, build, every test suite, the format check and the publish check, and
  the run still reports, so the required check is satisfied. A change that mixes such a file with anything
  else takes that other path's scope. `NoTestReadsALivingRulesFileTests` (Architecture) fails if a test names
  one, which is what makes skipping every suite sound. A merge of such a PR must also start no stand deploy
  (the flowos-ops half of #2878).
- **`light`** — every changed path is documentation or process material (`docs/`, `.claude/`, root `*.md`,
  issue/PR templates, `LICENSE`, `NOTICE`). Skips two things: every `FlowOS.Tests.Integration.*` test and the
  Release publish check. Restore, all linters, the strict build, the Architecture / Component / Unit suites,
  the format check and the secret scan still run — the Architecture and Component suites read `docs/`,
  `.claude/`, `.github/`, `AGENTS.md` and `src/` from the repository, so a documentation change can still
  redden them.
- **`full`** — everything else, and every doubt: an unlisted path (the rule is an allowlist), a change that
  mixes light and heavy paths, an empty or unreadable diff, a push to `main`, a manual dispatch. Local runs,
  the pre-push gate and the daemon pipeline never pass the flag, so they stay `full`.
- **`docs/` is not wholly light.** `docs/changelog/*.md` is embedded in `FlowOS.Web` and
  `docs/help/articles/*.md` is COPYed by the Containerfile; the classifier derives such
  paths from the build files themselves (a csproj attribute value, a Containerfile `COPY`/`ADD`), so a new
  embed is covered without anyone remembering to list it.
- **The skipped half is guarded.** `LightCiScopeSkippedSuitesDoNotReadDocumentationTests` (Architecture) fails
  if an integration test names a documentation path; such a check belongs in a suite that runs at every
  scope.
- A light or none run prints what it skipped as `[skipped: change scope …]` rows in the step table, and writes no
  build stamp, so the pre-push hook never mistakes it for a full pass.

## What a `ci` run fetches from outside (FlowOS#12611, A)

A run that depends on a third-party service can go red when that service has an outage, even though nothing
in the code changed. On 2026-12-11 the PowerShell Gallery answered «No match was found» for the pinned
PSScriptAnalyzer and turned `ci` red on a PR, three minutes after the same install had passed on `main`.

**The rule:**
- A tool comes from its **GitHub release**, the host that already serves the job's actions.
- The installer looks in the **cache first**, downloads with retries only when the cache is cold, and
  checks the download against a **sha256 pinned in `dev.ps1`**. The workflow reads every pin from
  `dev.ps1`, so the cache key and the install can never disagree.
- The pinned binary goes into `.flowos-tooling/bin`, which `dev.ps1` searches before `PATH`.
- `CiToolDownloadsGuardTests` (Architecture) fails when:
  - a `ci` step installs from a package gallery;
  - a step downloads with curl and checks no sha256 in the same step;
  - a pin the workflow reads matches no line in `dev.ps1`, or more than one.

**Each external source and how a run depends on it:**

| Source | What | How `ci` gets it |
|---|---|---|
| GitHub releases | gitleaks, shfmt, ruff, PSScriptAnalyzer (`.nupkg`) | Cache first. A cold cache downloads with `curl --retry 5` and checks the pinned sha256. ruff and gitleaks publish their own digests. shfmt and PSScriptAnalyzer don't, so their pin is the digest of the release asset, read on the date in `dev.ps1`. |
| nuget.org | NuGet packages (restore) | `actions/cache` on `.flowos-tooling/nuget/packages` (where `dev.ps1` points `NUGET_PACKAGES`), keyed by the package and project files. It falls back to the newest cache, which stays correct because a package of a given version never changes. NuGet's own restore retries cover the rest. |
| npm registry | lint devDependencies | `~/.npm` cached by `package-lock.json`; `npm ci --prefer-offline`. |
| codecov.io | the Codecov CLI, and the coverage upload | The action downloads its CLI and checks its signature. `fail_ci_if_error: false`: an outage of Codecov leaves `ci` green and only that run's upload missing. |
| Docker Hub | `postgres:16-alpine` for the container-backed suites | Pulled before the suites, with 5 retries. The tag is read from `SharedPostgresContainer`. |
| Microsoft download CDN | .NET SDK (`global.json`) | `actions/setup-dotnet`, which retries. Accepted: the SDK is too large to cache usefully, and the CDN is the SDK's only source. |
| GitHub | the actions themselves | Accepted: the job runs on GitHub, so an outage there stops the job either way. |

**Local setup** (`./dev.ps1 setup`) still installs ruff with pipx or uv, and PSScriptAnalyzer from the
Gallery. The pins above bind CI only. Its gitleaks download now checks the same digest.

## Migrated test databases are cloned from a template (flowos-ops#2537)

A container-backed test that needs the real schema must not migrate an empty database itself. Migrating
is the dominant cost of the integration suites — measured 2026-10-23: `ScenarioWorld` applies ~230
migrations (~6.5 s on a developer machine), each of the 76 `OutboxFixture` classes about as many, and each
of the Privacy classes the 78 of `PlatformDbContext` — roughly 130 identical migrations of the same schema
per run.

`SharedPostgresContainer.EnsureDatabaseFromTemplateAsync(name, key, migrate)` does it once per **test
process**: the first caller for a `key` migrates a template database, every caller (that one included) gets
its own database as `CREATE DATABASE … TEMPLATE …`, which carries the schema **and** the migrations-history
rows, so a later `MigrateAsync` on the clone has nothing to apply. The process drops its templates when it
exits.

- **The key names a migration set.** Two callers that pass the same key must run the same migrations; a key
  reused for a different set hands one of them a schema it did not ask for. `ScenarioWorld`, `OutboxFixture`
  and the Privacy project's `PlatformDatabaseTemplate` each own one.
- **Tests that exist to exercise migrations keep `EnsureDatabaseAsync` and migrate for real**
  (`Integration.Migrations`, the `*ResolvedByMigration` tests). A clone is already migrated, so it cannot
  test a migration.
- **Not shared between test projects.** Each project is its own testhost; a cross-process template would
  need a protocol for "who migrated, with which migrations" that a stale template could silently get wrong.
- Measured locally (n=2 each): Outbox 154/157 s → 62/65 s, Platform.Privacy 69/69 s → 22/21 s,
  Integration.Web 188/203 s → 179/180 s (its time is dominated by building a host per fixture, not by
  migrations). Pinned by `TemplateDatabaseTests` (`tests/Integration/FlowOS.Tests.Integration.TestKit/`).

## Web integration tests: four assemblies (#11155, #14095)

`Integration.Web.Accounts` holds sign-in, accounts, phone, social and Telegram doors; `Integration.Web.FirstParty` the API of the app and its sign-in; `Integration.Web.Studio` holds studio
integrations, permissions, conversations, the operator and the public API; `Integration.Web` holds the rest. A test goes where
the factories and fakes it uses live. What all of them share is in `tests/Integration/Web.Shared/` and is compiled into each
(a collection definition is found only in the assembly that declares it). The shared `xunit.runner.json` runs four threads:
on a 16-thread host the single assembly took 945 s with xUnit's default and 618 s with four (measured 2026-12-16).
One class runs its tests one after another whatever the thread count, so a class that grows past a few minutes sets the time of its
assembly: the tests of the app's API are one abstract base with the helpers and a class per subject.

## Local vs CI

- Local gate is fast feedback and pre-push safety.
- CI gate is the authoritative merge gate.
- Local bypass cannot override CI failures.

## Container Tooling Policy

- Container baseline for FlowOS is Podman/Podman Compose (see `docs/architecture/deployment.md` and `docs/architecture/stack.md`).
- Docker compatibility is allowed where needed, but quality gates and docs must avoid Docker-only assumptions.
- Container-related smoke checks must be runnable with Podman-compatible commands/configuration.

## Accessibility audit — axe-core in the component tests (#7522, D31-P1, DEC-289)

A new screen passes **axe A/AA = 0** before hand-over. The check lives in the component tests (`tests/Component/FlowOS.Tests.Component/Accessibility/`): `AxeAudit.RunAsync(markup, theme)` hands the markup a test rendered to a Node process (`axe-runner.js`: jsdom + axe-core, tags `wcag2a` and `wcag2aa`) and gets the violations back as data. A failing rule fails the test with **the rule id and the node** (`AxeResult.Describe()`).

| | |
|---|---|
| Dependencies | `axe-core` **4.14.1** (MPL-2.0 — a test-time tool, not shipped) and `jsdom` **26.1.0** (MIT), both exact devDependencies in the root `package.json`, locked in `package-lock.json`. 34 new packages in the lock (26 MIT, the rest ISC / BSD / Apache-2.0 / MIT-0 and the one MPL-2.0), about 7 MB in `node_modules` (axe-core 2.8 MB, jsdom 4.5 MB) |
| Network | none at test time: the packages come from `npm ci` (which `ci.yml` and `nightly.yml` run before the tests), jsdom is given no `resources` and loads nothing — checked by running the runner in a network-less namespace (`unshare -rn`) on a page with a remote image |
| What it sees | the structure jsdom can compute: names, roles, labels, landmarks, language. **`color-contrast` is off** — jsdom has no layout and no cascade from the app's stylesheets, so the rule could only answer «incomplete»; the contrast of the tokens is held by `InkContrastGuardTests` and `IdentityAvatarContrastGuardTests`, and the live pass reads the rest |
| Themes | `<html data-theme>` is carried as the app does; the structure does not change with it, so a screen is audited under both |
| Missing toolchain | an exception, never a pass: without Node or `node_modules` the audit throws («run `npm ci`») — «0 violations» must not be what an audit that could not run says. A fresh clone or a git worktree has no `node_modules`, so every audit test of a Component run fails with that one message (8 in one run, flowos-ops#3127): it is the checkout, not the change — run `npm ci` once in the tree you test from, then rerun |
| The control | `TheAudit_ReportsAnImageWithNoAlt_AndAButtonWithNoName_ByRuleIdAndNode`: the instrument reports both oldest A-level failures by id and node, and runs at least 7 rules |

Adding a screen: render its component in `AxeAccessibilityTests`, audit the markup under `light` and `dark`, and assert `Violations.Count == 0` with `result.Describe()` as the message. The screens covered today are `CookieConsent`, `AppearanceSettingsBody` and the titled `FlowEmptyState`; the others of the key list (`StudioSettingsBody`, `BookingSettingsBody`, …) join as their harnesses are made.

## Mutation testing (advisory)

Line coverage says a line ran, not that a test would notice if it were wrong. `./dev.ps1 mutate -Module <Module>` runs Stryker.NET against `src/Modules/<Module>/FlowOS.Modules.<Module>.Domain` with `tests/Unit/FlowOS.Tests.Unit.<Module>.Domain`, and writes the JSON and HTML report to `artifacts/mutation/<Module>/`. A surviving mutant is a line, guard or event the tests do not pin; the ones worth acting on are a removed `EnsureOpen()`-style guard, a dropped domain event and a flipped invariant condition.

**Every week** `.github/workflows/mutation.yml` (#11156, Sunday, also `workflow_dispatch`) runs it for every module that has a `tests/Unit/FlowOS.Tests.Unit.<Module>.Domain` project, uploads each JSON report, and writes one summary line and a table to the run page (`scripts/tooling/mutation-summary.ps1`). The scores are compared with `config/quality/mutation-baseline.json`: a score below its baseline is a warning on a green run, and raising a baseline is an ordinary PR. A module with no report, or with a report where not one mutant was detected, fails the run; a module with no baseline is named. The run uses Stryker's Microsoft.Testing.Platform runner (every test project is on it since #11845): under VSTest it does not reach the tests of xUnit v3. Its limit: a mutant in a static initializer survives there, because the test process is not restarted for it, so a module with tables of constants scores lower than under VSTest (measured on one host, 2026-12-25: Notifications 79.46 to 71.34, Gamification 82.42 to 78.96; Booking, Conversations and Integrations about 1 point; Shop and Attendance unchanged). `"ratcheted": false` keeps a module listed but not judged (Payments: it has no boundary tests yet). A new domain test project joins the run by itself; give it a baseline entry from its first report.

It is not part of `fast`, `ci` or the daemon pipeline, and nothing blocks on it (#8982, pilot on Attendance: 88.93 % to 90.74 % after fourteen tests, 1m12s per run with `--concurrency 4`). Measured on three domains (#8982, #8992, #8991, #8671, #8664; the maintainer host and a 4-core cloud container gave identical scores). Attendance rose from 90.74 % and Booking from 74.31 % after their gap tests landed:

| Module | Score | Survivors | NoCoverage | Time (maintainer host) |
|---|---|---|---|---|
| Attendance | 98.20 % | 8 | 3 | 69 s |
| Payments | 88.44 % | 47 | 21 | 110 s |
| Booking | 89.38 % | 36 | 14 | 45 s |

The spread is about 10 points (Payments 88.44 % to Attendance 98.20 %), so one threshold would be arbitrary for all three, and it stays advisory. The survivors worth acting on are now Booking's waitlist (43 of its mutants, waiting for the #8781 waitlist stack, tracked in #8671) and the money invariants of Payments (audit #8608; its score went from 80.55 % to 88.44 % with the tests of #9068, measured 29.10 on the maintainer host, 567 mutants tested). The only gate worth considering is a per-module ratchet (a score may not fall below its measured value); the boundary tests it needed for Booking and Attendance exist, Payments' do not yet. Equivalent mutants (a string in an exception message nobody asserts, a `FirstOrDefault` swapped for `First` where the earlier check already guarantees a match) are expected and are not a reason to write a test.

## M0 Blocking vs Advisory

Blocking in M0:

- restore/build/test failures in CI;
- required process-guard failures (`issue-process-guard`, `pr-process-guard`);
- formatting gate failures when enabled in CI baseline.
- correctness-risk analyzer/nullable warnings when explicitly promoted to blocking in specific gate stages.

Advisory in M0 (until explicitly promoted):

- coverage thresholds (report and trend first);
- optional analyzer/linter signals not yet stabilized;
- non-critical script/document lint checks where false-positive risk remains.
- style-only and documentation-only analyzer signals.

## Suppression and Exclusion Policy

Rules:

1. No silent suppression.
2. Every suppression/exclusion needs:
   - scope (file/rule/project),
   - reason,
   - expiry/revisit condition when practical.
3. Prefer narrow suppression over global disable.
4. Suppressions must be reviewed in PR and tracked in docs/comments.
5. If a suppression protects noisy tooling debt, open a follow-up issue.
6. `#nullable disable` is not allowed without documented rationale and review.
7. Null-forgiving operator (`!`) must be intentional and reviewable in changed code.

## A guard that reads source must distinguish a DECLARATION from a MENTION

Trace: `#3063`. Applies to every test that parses source, CSS, or Markdown with a regex.

A guard that pattern-matches text tends to count a **mention** of a thing as an **assertion** of it. It then reports documentation as a defect — and the natural fix for that report is to delete the sentence, so the guard ends up editing the docs it was meant to protect. This has happened three times, in guards written by two different people:

| Guard | The mention it read as a declaration |
|---|---|
| `ScopedCssRenderGuard` (`#3002`) | A CSS **comment** in `Profile.razor.css` explaining that `.pf-av-edit[b-profile]` would match nothing — reported 14 times, as the very sentence documenting the bug the guard exists to catch. |
| `TokenAllowlistGuardTests` (`#3056`) | A comment naming `--el` counted as a use of it, so the guard failed on a token whose only remaining occurrences were prose. |
| `PageSpecRouteGuardTests` (`#3063`) | Same-line **prose**, not a comment: every backticked path on the `**Route**` line was read as declared, including one named because it had been REMOVED. |

**The rule.** Ask what makes something a declaration and match *that*, rather than matching the thing's shape wherever it appears. Usually the answer is a **position** (the head of a metadata cell, the left side of a `:`) or a **context** (outside comments, outside string literals). Comments are one kind of mention; same-line prose is another; a string literal in test data would be a third.

**Two obligations follow, and skipping the second is how this rule turns into its own defect:**

1. **Prove the narrowing.** A fixture showing the mention is no longer reported.
2. **Prove the guard still fails on a real violation.** *A guard that stops reporting prose by also going blind is the worse outcome*, and the two are indistinguishable from outside — both are green. Every narrowing therefore ships with a test that the guard still speaks. In practice this means lifting the detection rule out of the scan loop into a function that takes text and returns findings, so fixtures can drive it; a rule reachable only through the real tree can be shown to stay quiet, never to still catch anything.

**Prefer failing loudly over skipping.** When a positional parser cannot read its target, it must report that, not continue. Silence in a guard reads as a pass, so a reformatted file would otherwise switch the check off with nothing to show for it.

**A guard may also be RIGHT about the text and wrong about the rule.** Trace: `#3631`. `PageSpecRouteGuardTests` reported `docs/ui/pages/s/[Slug]/spec.md` for declaring a route with no `@page` — correctly, by its own terms. But `AGENTS.md` requires canon to be written **spec-first, before the code**, so the first spec of any new page has no route yet *by design*. The guard and the rule contradicted each other and the guard won silently: a canon-only PR could not go green, so canon would have had to arrive with the code it exists to precede. Two claims that look identical to a regex — *this spec drifted* and *this page is not built yet* — are opposite facts.

The exception that resolves it is worth copying, because "add an escape hatch" is normally how a guard becomes advisory:

1. **It costs something.** The `**Page file**` cell must name the issue that builds the page (`— not yet created (#N)`), the same discipline the repo already requires of `[Fact(Skip=…)]`. A bare keyword would be the opt-out this guard was written to refuse.
2. **It is positional, like the rule above.** Read from that cell only — prose elsewhere in the spec saying some page is unbuilt exempts nothing.
3. **It is SELF-CLEARING, and this is the load-bearing half.** Once the route exists, the marker is itself an offence. Without that, a page built and later deleted keeps its exemption and the guard goes quiet about exactly the drift it is for. An exception that outlives its reason is how a guard turns advisory with nobody deciding that it should.

## A registration is proven by BUILDING the container, not by finding its text

Trace: `#3450`. Guard: `ProductionServiceGraphTests` (`tests/Integration/FlowOS.Tests.Integration.Web/`).

Until this gate existed, nothing in the repo ever built the container `Program.cs` authors. Three mechanisms looked like they did and none does:

| Mechanism | What it actually proves |
|---|---|
| `OrphanedHandlerGuardTests` | Textual: some source file names the handler. A caller exists — never that the container can build it. |
| Component tests (e.g. `RescheduleClientTests`) | The call site works against a `ServiceCollection` **the test authored**, not the one `Program.cs` authors. |
| `WebApplicationFactory<Program>` tests | They do build the real graph, but every one calls `UseEnvironment("Test")`, and `WebApplicationBuilder` enables `ValidateOnBuild`/`ValidateScopes` **only in Development**. The collection is built and never validated. |

So a missing `AddScoped` or a typo shipped green through every gate and surfaced at first use — a 500 in front of whoever reached the feature first. `Program.cs` states this consequence in prose for a different port; nothing enforced it.

**The gate is two checks, and neither subsumes the other:**

1. `ValidateOnBuild` on the real collection — every descriptor's constructor parameters are registered. It resolves nothing and runs no constructor or factory delegate.
2. Resolution of every FlowOS-owned service type inside a scope — constructors and factory delegates actually run, and `GetServices` builds **every** implementation of a multiply-registered type (`ISeedScenario`, `IOutboxEventHandler`, `IHostedService`), not just the last one.

Measured, not assumed: a service whose constructor throws passes (1) and fails (2); deleting one `AddScoped` line fails both, naming the missing port and each handler that needs it.

**Excluded by construction, and say so rather than implying coverage:** open-generic and keyed registrations are skipped — neither is resolvable by service type alone. Both remain unproven by this gate.

## Relationship to M0 Quality Issues

- `#38`: local CI entrypoint (`dev.ps1`) foundation.
- `#39`: hook integration for fast local checks.
- `#40`: CI baseline as authoritative gate.
- `#41`: lint/analyzer baseline feature scope.
- `#47`: analyzer/lint baseline configuration follow-up.
- `#48`: Podman-compatible container smoke baseline.

This policy document is the governance layer across those implementation tasks.

## PR Requirements

PR must include:

- commands run (or explicit reason not run);
- test evidence summary;
- coverage statement when coverage tooling is active;
- traceability block updates for non-trivial changes.

## Failure Handling

- Gate failures must be addressed before merge.
- If temporary waiver is approved, record rationale in PR notes.
- Repeated failures should result in workflow/tooling hardening tasks.

## References

- `docs/architecture/testing-strategy.md`
- `docs/process/local-tooling-environment.md`
- `docs/process/definition-of-done.md`
- `docs/process/project-management/project-health-dashboard.md`


## Trace IDs

| Trace ID | Scope | Owner doc |
|----------|-------|-----------|
| `TRC-QUALITY-001` | Release readiness quality evaluation — aggregates drift, release readiness, and PR evidence signals into a gate verdict | This document / `#142` |
