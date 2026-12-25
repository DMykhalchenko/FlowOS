# Automated Security Scanning — SAST / SCA / image / DAST (#2395, #4210, #9892)

Trace ID: TRC-PROC-QUALITY-001

Research into free/OSS "Veracode/AppScan-class" scanning, and what FlowOS adopts. Baseline: 2026-07-11.

## Summary

- **SCA (dependency vulnerabilities) — adopted, four layers:**
  - GitHub **Dependabot**: standing and scheduled, against the GitHub Advisory DB. Does not gate.
  - The CI **`audit`** step, which blocks a PR (#4209).
  - **Dependency review** on every PR (#12611). It fails on a dependency the PR adds or changes when that
    dependency has a high-or-above advisory or a licence outside the allow-list. Not a required check yet.
  - The on-demand **`./dev.ps1 security`** target, which runs the same command as `audit` locally.
    Gating only when `FLOWOS_HOOK_SECURITY=1` is set or inside `./dev.ps1 ci`.
- **SAST (code analysis) — the in-build baseline was NARROWER than this document claimed until #4207:**
  the NETAnalyzers **Security** category runs in-build at `warning` and is gated by the #2394 Release
  warnings-as-errors rule, but `AnalysisMode` was unset, so only the default subset of CA rules was
  enabled at all. See *SAST — what was actually running* below. Deeper commercial-class SAST is the one
  place where the *free* landscape is genuinely limited for a **private** repo — documented honestly
  below rather than force-fit.

## SCA — adopted

### The gate this section used to claim, and did not have (#4209, 2026-08-19)

Until #4209 this document said SCA was adopted in "two layers". That was true of Dependabot and
optimistic about everything else, and the gap was not academic — a **high severity** SSH.NET advisory
(GHSA-q939-rpr3-3284, transitive through `Testcontainers.PostgreSql`) sat on `main` behind a green
`flowos/ci` check until #4190 found it by hand. Three mechanisms were believed to cover it:

| believed | what it actually did |
|---|---|
| `NuGetAudit` + Release `TreatWarningsAsErrors` (#2394) | The CI `restore` step runs with no `-c Release`, so `Configuration` is Debug where that property is deliberately `false` — the one step that evaluates the audit could not fail on it. `build` replays a restore-origin warning from `project.assets.json` as a **warning**. flowos-ops#1274. |
| `./dev.ps1 security` | On-demand only. In no pipeline, non-blocking by default. Gated nothing unless a human ran it. |
| Dependabot | Genuinely worked, and still does. It is the standing scheduled layer, not a PR gate. |

**What now gates: the CI `audit` step** (flowos-ops#1280), which runs immediately after `restore`:

```
dotnet restore <sln> --force -p:WarningsAsErrors=NU1901%3BNU1902%3BNU1903%3BNU1904
```

`./dev.ps1 security` runs the **same** command, so a local green and a CI green mean the same thing,
and `./dev.ps1 ci` enforces it (the standalone `security` stage stays non-blocking per repo
convention; `FLOWOS_HOOK_SECURITY=1` enforces it there too).

**Why not `dotnet list package --vulnerable`, which is the obvious command and was what `dev.ps1` ran.**
Measured on this solution, warm workspace, 2026-08-19: it **exits 0 while reporting findings**, takes
~2 minutes (1m51s even with `--no-restore`, against 12s for the command above), and — decisively — it
does **not** honour `NuGetAuditSuppress`, so it reported the one advisory this repo has deliberately
and reviewably suppressed then (`GHSA-pgww-w46g-26qg`, #3057; removed 2026-12-25). A gate the repo could only answer by keeping
a second suppression list is the same drift this change removes. Run it by hand when you want to see
advisories that ARE suppressed — that is the one thing it can show and the audit step cannot.

`--force` is load-bearing for a reason other than warm-vs-cold: a no-op restore does replay its cached
audit warnings (measured — an identical repeated invocation still exits 1), but a replay answers from
the assets file written when the tree last changed, and **an advisory is published without anyone
touching the tree**. Forcing re-resolution means a package that became vulnerable overnight turns the
next run red instead of waiting for the next dependency edit.

The four codes rather than `-warnaserror`: the step enforces exactly the audit and is independent of
the repo's own Release warning policy. `-warnaserror` would also promote `NU1608`/`NU1701`
version-conflict noise, and a step called `audit` going red over a version conflict teaches everyone
to read `audit` reds as noise.

**Refusal observed**, on a warm tree, in both directions: with `NuGetAuditSuppress` removed the command
exits 1 naming `NU1902`, `AngleSharp` 0.17.1 and the advisory URL across 8 projects; with it restored,
exit 0 and no `NU19*` lines. The control is a real transitive advisory, not a planted package, so the
same experiment also proves transitive coverage.

**flowos-ops#1274 does not become dead weight**, and must not be closed as covered by this: it is about
the `restore`/`build` steps' own warning promotion and covers every `NU*` code, not only the audit
four. Conversely the `audit` step remains the only one that re-queries advisories on an unchanged tree.

### Real run (baseline, 2026-07-11 — superseded, kept for the record)
`dotnet list FlowOS.sln package --vulnerable --include-transitive` → **0 vulnerable packages** across all
~100 projects. Re-run 2026-08-19 that number is no longer 0: the same command reports `AngleSharp`
0.17.1/1.4.0 (`GHSA-pgww-w46g-26qg`), because it does not read the `NuGetAuditSuppress` entry #3057 added
for exactly that advisory. The gate's answer, which does read it, is 0 — see above for why the two
disagree and which one the pipeline uses. One **deprecated** package: `xunit 2.9.3` (Legacy → xunit.v3) — not a vulnerability; the
v2→v3 migration is a separate, larger follow-up, not in this task's scope.

### What's wired
1. **`.github/dependabot.yml`** — NuGet (via Central Package Management, `Directory.Packages.props`) +
   GitHub Actions ecosystems, weekly. Dependabot cross-references the dependency graph against the GitHub
   Advisory DB and opens PRs for vulnerable/outdated packages, which run through the daemon CI like any
   PR. Free on private repos. Minor/patch bumps are grouped to limit noise; **security** updates always
   open their own PR. This is the *standing scheduled* SCA.
2. **The CI `audit` step** (flowos-ops#1280) — the blocking PR gate, described above. Required, so a
   build node that does not declare it is refused the job rather than silently skipping it.
3. **`.github/workflows/dependency-review.yml`** (#12611, C) — runs on every PR.
   - **What it judges:** only what the PR adds or changes, by comparing the dependency graph of the PR's base
     and head. Existing dependencies are not re-judged until a PR bumps them.
   - **Vulnerabilities:** `fail-on-severity: high`, over both scopes (`runtime, development`). Every npm
     package here is a devDependency, and the action's default scope (runtime only) would judge none of them.
   - **Licences:** the allow-list is MIT, MIT-0, ISC, BSD-2-Clause, BSD-3-Clause, Apache-2.0, PostgreSQL,
     OFL-1.1 and MPL-2.0. MPL-2.0, ISC and MIT-0 were added by the owner on 2026-12-11.
   - **Measured from the repository's SBOM, 2026-12-11** (344 packages):
     - The graph has a licence for every npm package and for none of the 61 NuGet ones, so the licence half
       judges npm only.
     - **NuGet licences are judged by `./dev.ps1 ci` instead** (#13468, after PDFsharp 6.5.1 brought AGPL-3.0 to
       `main`): `dependency-report.ps1 -EnforceNuGetLicences` reads them from the restored `.nuspec` files, over
       every package the solution resolves, and fails the run on one that is neither allowed here nor accepted in
       `config/security/dependency-exceptions.json`. An acceptance names the package, not a version: a later
       release of an accepted package is not judged again.
     - 4 npm packages are outside the list and would turn this red the first time a PR bumps them:
       `argparse` (Python-2.0), `mdn-data` (CC0-1.0), `lodash.truncate` (CC0-1.0 AND MIT) and `uri-js`
       (BSD-2-Clause AND BSD-2-Clause-Views).
4. **`./dev.ps1 security`** — the same command, on demand. Non-blocking by default (repo convention);
   `FLOWOS_HOOK_SECURITY=1` makes it fail on findings, and `./dev.ps1 ci` enforces it unconditionally
   so the local mirror of the pipeline agrees with the pipeline.

> Also enable GitHub's repo-level **Dependabot alerts + security updates** (Settings → Code security) —
> that surfaces advisories and auto-PRs security fixes independently of `dependabot.yml`'s version-update
> config. It's a repo setting, not a committed file.

## SAST — what was actually running (#4207, measured 2026-08-19)

The line above this section used to read as full security coverage. It was not, and the gap is worth
stating precisely because the mistake is easy to repeat:

- `AnalysisLevel=latest` selects the rule **version**, not how many rules run.
- `AnalysisMode` was **unset**, so only the default subset of CA rules was enabled.
- `.editorconfig`'s `dotnet_analyzer_diagnostic.category-Security.severity = warning` sets the severity
  of the security rules that are **on**. **Bulk category configuration cannot switch on a rule the mode
  leaves off** — measured on a probe project carrying this repo's own `.editorconfig`: `new Random()`
  produced no `CA5394` under the repo configuration and did produce one under `AnalysisModeSecurity=All`,
  same code, same file, same analyzer version.

So this document's "Net posture" overstated the SAST half while being accurate about Dependabot. #4207
sets **`AnalysisModeSecurity=All`** in `Directory.Build.props`, which is the whole security category
rather than its default subset.

**What that surfaced, on the full solution:** `CA2100` ×24 (7 files) and `CA5394` ×20 (1 file) — 44
diagnostics, **zero defects**. Every `CA2100` site builds its SQL from compile-time literals (a schema
or table name is an identifier and cannot be parameterised); every `CA5394` site is `new Random(seed)`
seeding a deterministic avatar rendering, where a cryptographic RNG would break the feature rather than
secure it. Both rules stay **enabled**, with exceptions scoped in `.editorconfig` to the files that
provoked them — so the next occurrence anywhere else still fails the build.

**Why not the whole analyzer surface.** `AnalysisMode=Recommended` was measured on the same solution:
**10,442 warnings across 24 codes**, of which **9,346 are `CA1707`** — "identifiers should not contain
underscores", which fires on every `MarkPresent_IsIdempotentOnRepeat` test name `AGENTS.md` requires.
Adopting it would put the analyzer gate in direct conflict with a mandated house convention. The
remaining ~1,096 across 23 codes are a separate triage, not a side effect of a security change.

## SAST — landscape and decision

| Option | Free? | Fit |
|---|---|---|
| **NETAnalyzers Security rules** (CA2100, CA3xxx, CA5xxx…) | yes, in-tree | **Already adopted.** `.editorconfig` sets `category-Security.severity = warning`; they run in-build and are now gated by #2394 (Release warnings-as-errors). This is the in-build SAST baseline. |
| **Semgrep OSS** | yes (external CLI) | Viable deeper SAST (C# rulesets). External tool, not in-build; best as an occasional/CI scan, not a per-commit gate. Recommended as the next step if the CA baseline proves insufficient. |
| **GitHub CodeQL** | **adopted 2026-12-11** | Code scanning is free for **public** repos. It was unavailable while the repository was private, because there it needs GitHub Advanced Security (paid). **Default setup** has been on since the flip (#12542 item 10): C#, JS/TS, Python and Actions, default query suite, on push, PRs and weekly. The owner chose default setup over a workflow, so no CodeQL workflow is in this repository (#12611). |
| **SecurityCodeScan** (Roslyn analyzer) | yes | An in-build SAST analyzer, but adding it under the #2394 gate means every finding becomes a build error to triage up-front; deferred to avoid a large unscoped cleanup — evaluate with a real run first. |

**Decision:** the CA Security-category analyzers (in-build, gated) are the adopted SAST baseline now; a
deeper dedicated SAST (Semgrep OSS scan, or SecurityCodeScan after a triaged run) is the documented next
step, not force-fit in this pass. CodeQL was unavailable free while the repository was private. Its
default setup has run since the repository went public (2026-12-11, see the table above).

### First CodeQL triage (#12621, 2026-12-11)

The first analyses of `main` left 69 open alerts (8 high, 61 medium). Each one was read against the code.

| Rule | Alerts | Verdict |
|---|---|---|
| `cs/cleartext-storage-of-sensitive-information`, `cs/exposure-of-sensitive-information` (links) | 2: the reset and confirmation mailers (the phone-claim mailer did the same and was not flagged) | **Fixed.** With no SMTP host configured they wrote the whole link, token included, to the log at Error. Anyone who can read the logs could then reset that person's password. The link is no longer logged. The person asks for a new one once the host is configured. |
| `cs/exposure-of-sensitive-information` (addresses) | 19: log lines naming a person's e-mail address | **Fixed.** Every such line writes the address through `EmailMask` (`n•••@gmail.com`). The helper moved to `BuildingBlocks.Application/Privacy` so a module can reach it. |
| `js/xss-through-dom` | 2: `telegram-signin-waiting.js` | **Fixed.** The script follows its `data-*` addresses only when they stay on the page's own origin. |
| `cs/web/cookie-secure-not-set` | 1: the culture cookie | **Fixed.** `Secure` is set on HTTPS. |
| `cs/log-forging` | 21 | **Dismissed: false positive.** Logs are written by `CompactJsonFormatter`, which escapes control characters, so a value cannot start a new log line. |
| `cs/cleartext-storage-…`, `cs/exposure-of-sensitive-information` (constants) | 12 | **Dismissed: false positive.** They log the channel name `"Email"` or a template key, not an address. |
| `cs/cleartext-storage-…`, `cs/exposure-of-sensitive-information` (ids) | 7 | **Dismissed: false positive.** An account or actor id (a Guid), not personal data. |
| `cs/web/unvalidated-url-redirection` | 3 | **Dismissed: false positive.** The target is a fixed or canonical path plus the request's own query string, so it cannot name another host. |
| `js/xss-through-dom` | 1: `theme.js` | **Dismissed: false positive.** The script swaps a favicon's file name and keeps the query string the server wrote. |
| `py/clear-text-storage-sensitive-data` | 1: a hook test | **Dismissed: used in tests.** The data is a fixture. |

Scorecard's own SAST alert clears as commits land with a CodeQL result. Fuzzing and CII Best Practices are open decisions for the owner.

## Weekly report (#11158)

`.github/workflows/security-weekly.yml` runs on Sunday, by hand, and on a pull request that changes the report itself.
It is report-only: a finding is a warning on a green run, and a report that could not be produced fails it.

| Artifact | What it holds |
|---|---|
| `semgrep-sarif` | Semgrep OSS scan with the `p/csharp`, `p/dockerfile` and `p/secrets` rule sets |
| `sbom-cyclonedx` | every NuGet and npm component the solution resolves, `pro/` included |
| `package-report` | vulnerable, deprecated and outdated NuGet packages |
| `licence-report` | licences checked against the allow-list of `dependency-review.yml` |

The one summary line is on the run page. A finding that was looked at and accepted goes, with its reason, into
`config/security/dependency-exceptions.json`; a Semgrep finding can also be silenced in the code with `nosemgrep`.
The script is `scripts/security/dependency-report.ps1`, its test `tests/Scripts/Test-DependencyReport.ps1`.
CodeQL is not part of it: GitHub's default setup already runs it.

## Image scanning — adopted (#4210)

The sections above cover SCA (managed NuGet dependencies) and SAST (our own code). Neither says
anything about the container image's **OS/base-image layer** — `mcr.microsoft.com/dotnet/sdk:10.0.300`
(build stage) / `aspnet:10.0` (runtime stage) — which is where most published CVEs against a running
container actually live, and which nothing scanned before this task. FlowOS is publicly live at
flowos.in.ua, serving real tenants from that image.

**Where it runs, and why not on every PR:** the **staging-deploy path**
(flowos-ops `DeployStepBuilder`), not the per-PR `flowos/ci` gate. A PR does not change the base image
most of the time, so gating every PR on it would slow every PR down for no benefit. The build stage's
base is now pinned to an exact SDK patch matching `global.json` (#4229) — it no longer changes silently
at build time, only on a deliberate `Containerfile`/`global.json` edit. The **runtime** stage
(`aspnet:10.0`) is deliberately left floating: `global.json` has no opinion about it (it pins the SDK,
not the ASP.NET runtime), and staying on the floating tag is what lets a Microsoft security patch reach
staging on the next deploy without a commit — the tradeoff this image scan exists to make safe. Four
steps run between `container-build` and `container-login`/`container-push` — refuse before the image
reaches the registry or staging, not after:

1. `image-scan-reset` — deletes the previous run's tarball (`rm -f`), and **this step is not
   housekeeping**. The tarball path is fixed on purpose (a per-sha one can never be cleaned up when
   the *gating* step's own failure ends the run), and `podman save -o` refuses a path that already
   exists — so without this step the export below passes on a build node's **first** staging deploy
   and fails on every one after it, with podman's message naming the archive format rather than the
   leftover file. That cost staging two merges before it was read as a stale path
   (flowos-ops#1286/#1287). The delete runs inside the scanner's own container, not on the host, for
   the same reason the steps below do: the host executing a step is not guaranteed to have a POSIX
   shell (a build node may be Windows), while the tool's image always does. `rm -f` is silent on a
   missing file, so a fresh node is unaffected.
2. `image-scan-export` — `podman save` the just-built image to a tarball (no registry pull, no
   docker-socket mount into a nested container — see flowos-ops#1283 for why a self-contained tarball
   was chosen over `trivy --image-src podman`). **The tarball shape is intentional-for-now, not the
   end state:** the decided direction is to scan from a local registry on the build node instead,
   which removes that whole failure class rather than patching one instance of it — deferred by the
   owner while the deploy path is unblocked, with the design and its costs in flowos-ops#1288.
3. `image-scan-report` — pinned `ghcr.io/aquasecurity/trivy:0.56.2` against that tarball,
   `--severity HIGH,CRITICAL`, **non-gating** (exit forced to 0). Prints findings for visibility; a
   deploy is never blocked by what this step reports.
4. `image-scan` — the same scanner, `--severity CRITICAL --exit-code 1`, **gating**.

**Severity threshold, decided and written down** (the DoD explicitly required this, not left
implicit): **CRITICAL blocks, HIGH is visible but does not block.** Measured 2026-08-19 against the
exact image `Containerfile` builds today: 0 CRITICAL findings (a clean baseline to adopt against), but
3 HIGH findings with no released fix at scan time (CVE-2026-45447, CVE-2026-45591, CVE-2026-62901,
against the base image's OpenSSL/ASP.NET Core/.NET runtime layers). A HIGH threshold would have
blocked every deploy from the day this shipped, on findings nobody could act on — the failure mode
this doc's own framing warns about ("a scanner that blocks on every LOW finding gets disabled in a
week"). `image-scan-report` exists so HIGH is not fully dark until it becomes CRITICAL: a human can
watch the count, without the pipeline blocking on something it cannot fix.

**Refusal observed**, both directions, via the exact `podman save` + `trivy --input` shape that ships:

| image | severity CRITICAL | exit |
|---|---|---|
| `mcr.microsoft.com/dotnet/aspnet:10.0` (current Containerfile base) | 0 findings | 0 |
| the real FlowOS image built from the current `Containerfile` | 0 findings | 0 |
| `mcr.microsoft.com/dotnet/aspnet:6.0` (deliberately outdated tag) | 8 CRITICAL | 1 |

**Also verified: an unreachable vulnerability DB does not read as a clean scan.** Pointing trivy's DB
source at a nonexistent repo, and separately running with no network at all, both produced trivy's own
`FATAL` init error and exit 1 — never a false "0 findings" green. "Unable to compare" is not a claim of
health (AGENTS.md → Evidence).

**Implementation:** flowos-ops#1283/#1284, plus #1287 for `image-scan-reset` (`ImageScanTool`, `DeployStepBuilder`) — the execution
surface lives in that repo, same split as the `audit` step (#4209/flowos-ops#1280). No fleet
`flowos update` rollout is required: these steps ride as `ResolvedSteps` (built centrally, dispatched
verbatim), exempt from the `NodeStepSupport.CanRunSteps` fleet-declaration mechanism that
`CiSteps.Default` steps (`lint`, `secrets`, `audit`) need.

## DAST on staging — adopted (#9892)

Everything above reads code, packages or an image. None of it sends a request to the running site, so
none of it sees what only a running site shows: a missing header, an exposed file, a weak TLS
configuration, an endpoint that answers when it should refuse. Owner decision 2026-11-09 (pentest, task
B): staging may be scanned actively, and a Cloudflare exception for the scanner is allowed.

**What runs** — one script, `scripts/security/dast.ps1`, three scanners in pinned containers:

| Scanner | Image | `passive` | `active` |
|---|---|---|---|
| OWASP ZAP | `ghcr.io/zaproxy/zaproxy:2.16.1` | `zap-baseline.py` — spider and passive rules, nothing is attacked | `zap-full-scan.py` — attacks the site, authenticated |
| Nuclei | `projectdiscovery/nuclei:v3.11.1` | High and Critical templates | the same |
| testssl.sh | `drwetter/testssl.sh:3.2` | TLS configuration of the host | the same |

**When** — `passive` after every staging deploy, never blocking the deploy; `active` on a schedule
(weekly, off hours). The scheduler, the chat report and the Cloudflare exception are in flowos-ops
(`docs/runbooks/dast-staging.md`), the same split as the image scan.

**Threshold, as for Trivy: the report is always visible, only a confirmed High or Critical fails.**

| Scanner | Confirmed High/Critical means |
|---|---|
| ZAP | risk High **and** confidence High or Confirmed. A High at Medium or Low confidence is printed as `visible`, not blocking |
| Nuclei | severity high or critical — a template reports only what its own matcher matched |
| testssl.sh | severity HIGH or CRITICAL |

Exit codes: `0` nothing confirmed, `1` a confirmed High/Critical, `2` bad arguments, `3` refused target,
`4` a scanner left no report. **Exit 4 is not a clean run**: a scanner that crashed, timed out or could not
reach the host must not read as «no findings» (AGENTS.md → *Evidence*). The first run of this script on a
clean control returned exit 4 for exactly that reason — ZAP could not read its config — and the gate said
so instead of printing a green.

**Limits, enforced in the script and not left to whoever runs it:**

- **Production is never scanned, passively or actively.** The target must be on an allow-list
  (`staging.mykhalchenko.org`, loopback for the controls); anything else — `flowos.in.ua`, `app.…`,
  `grafana.…`, a typo — is exit 3 before a container starts. An allow-list, not a deny-list, because a
  deny-list is wrong for the host nobody thought to write down.
- **No SMS, no email, no payments.** `scripts/security/dast-exclusions.txt` lists the path patterns ZAP
  never requests: phone and login-code routes, password reset, email change, invites, feedback, checkout,
  payment callbacks, inbound webhooks, sign-up and deletion. A route that can send a message is added
  the day it exists; none is removed to make a scan «complete».
- **Staging stays up.** ZAP runs two threads per host with a 200 ms delay, Nuclei at 25 requests a
  second, High and Critical templates only (all templates ran for over ten minutes against a one-line page).
- **Personal data stays out of reports.** The summary carries a scanner, a severity, a rule name and a
  path — no query string, no response body. A confirmed finding becomes an issue **without exploitation
  steps in the title**; details go to the owner, not the issue or the chat.
- **The credential is not on a command line.** `FLOWOS_DAST_HEADERS` (the Cloudflare Access service
  token and the session, one `Name: value` per line — the session is either a hand-copied `Cookie:` that expires, or, preferably,
  `X-Flowos-Stand-Session: <seeded account e-mail>;<stand secret>`, which `dast-stand-session.ps1` exchanges for a fresh cookie of that
  account at run time through `/account/stand-session` of the verification stand (#10061); the pseudo-header and the secret never reach
  the scan or the log, the endpoint exists only on staging and local, and the server accepts only a seeded stand account) is written to a file for the containers and
  deleted when the run ends.

**Refusal observed**, both directions, passive mode, against a local control (2026-11-09):

| target | scanner result | exit |
|---|---|---|
| a static page | ZAP: info 1, low 5, medium 2 · Nuclei: none | 0 |
| the same page plus `/.env` and `/.git/config` | Nuclei: high 3 (`.env` file discovery ×3) | 1 |
| `https://flowos.in.ua`, passive or active | `REFUSED` | 3 |
| a scanner with no report (ZAP could not read its config) | `NO REPORT from: zap` | 4 |

`tests/Scripts/Test-Dast.ps1` pins the threshold (a High at Medium confidence does not block; a Medium at
High confidence does not block), exit 4 for a missing and for an unreadable report, and the refusal of
three production hostnames in both modes.

**What the first scan found, and what was done (#9987, #9985, #9986).**

- **Cookies without `Secure` (#9987).** Measured on staging: a page that sets the antiforgery cookie sent it with no `Secure`, **even for a request that
  carries `X-Forwarded-Proto: https`** — while the same build, run on a developer machine, honours that header. The cause on staging was not found
  (the forwarded-headers options are as the code states them). So the scheme of a deployed environment is now stated, not inferred (`Program.cs`, after
  `UseForwardedHeaders`): in Production, Staging and Demo a request **is** https, and `SecureCookiePolicy` makes the session and the
  antiforgery cookie `Always` Secure there (Development, the local Container and the test hosts talk plain http on purpose and keep `SameAsRequest`). Both halves are needed: `Always` alone makes the antiforgery service refuse a request it thinks is not SSL —
  it logs an error and sends no cookie at all, which is worse than an unmarked one. If the unexplained discrepancy matters later (the app is ever exposed
  directly over http), this is the line to revisit. Pinned by `SecureCookiePolicyTests` (each environment) and an integration test that asks a
  plain-http request to a Staging host for the antiforgery cookie, requires `secure`, and shows the same page on a test host sends it without; the test fails without the scheme line.
- **`Permissions-Policy` (#9987).** Set on every route except the Telegram Mini App: `camera`, `microphone`, `geolocation`, `payment` and `usb` denied — the
  features no page uses (a photo comes from the file picker, a place is an address, payment is a redirect). Clipboard and share are not listed: not denied
  by default, and used.
- **`POST /culture/set` took no token and could change a signed-in user's language (#9985).** The form is posted from every layout, anonymous included, and
  has no antiforgery token (`DisableAntiforgery`, on purpose), so a token was not the fix. The endpoint now reads the browser's own statement of where the
  request came from: `Sec-Fetch-Site: cross-site` and `same-site` get a 403 and no cookie is written; `same-origin` (our own page), `none` (a typed or
  bookmarked address) and a request with no such header (never a browser's cross-site form) work as before. It is a defence against a victim's browser, not
  a lock against a hand-made request, which could have set its own cookie anyway. Pinned by an integration test that posts all five shapes to the running app,
  and fails when the check is removed. `POST /ui/press-sound` has the same shape and the same exposure (a cosmetic preference); it was not changed here.
- **Two `Content-Security-Policy` headers on every rendered page (#9986).** Counted on staging route by route: two on each page that Blazor renders (`/`, `/pricing`,
  `/practitioners`, `/s/…`, `/embed/s/…`, `/error/404`), one on static files, `robots.txt`, `sitemap.xml`, `/media` and the Mini App. The second was
  `Content-Security-Policy: frame-ancestors 'self'` — **Blazor's own default for its endpoints**, not an edge or proxy rule (the web container answered it
  directly). Two policies intersect, so it did not weaken ours, but it would have beaten the studio origins the booking widget's framed page declares
  (ADR-0024): a widget on a studio's own site is not `'self'`. `SecurityHeadersMiddleware` is the one place the policy is stated, so Blazor's is switched off
  (`ContentSecurityFrameAncestorsPolicy = null`) and a response carries one. The ZAP notice about directives «missing from the header» came from that second,
  one-directive policy and goes with it. Pinned by an integration test that counts the header on four rendered pages and fails when the default returns.
- **No CAA record on the staging zone** (the same scan) is a DNS setting, not an application one: recorded for the owner, not changed here.

**Also on a runner, against a stack of its own (#11439, owner 25.11).** `.github/workflows/dast.yml` (weekly cron + `workflow_dispatch`, no
required status) runs `./dev.ps1 dast`: the ZAP baseline scan, through the same `scripts/security/dast.ps1` (`-Scanners zap`, so Nuclei and testssl are not
run and not required in the verdict), against the self-contained stack `compose.yaml` + `compose.e2e.yaml` brings up on the runner — the stack the
`e2e.yml` run uses. It needs no staging, no secret and no Cloudflare Access, so nothing has to be provisioned. The verdict is the one above (a
confirmed High fails the run) and a run with no ZAP report is exit 4, never green; the report is uploaded as the `zap-report` artifact. The first
`workflow_dispatch` run is the measurement of its duration, and the schedule is the owner's to tighten. It does not replace the staging scan: the
demo seed profile is not what staging serves.

**Not covered by a scanner, by design** — the manual runbook, `docs/process/pentest-runbook.md`:
Burp, the SignalR circuit, ASVS L2, the paywall, webhook forgery. A scanner does not understand that
swapping an id in a circuit message is the attack.

## Secrets in history — weekly, against a baseline (#11157)

`ci` scans `git archive HEAD`, the tree a pull request carries. What becomes public with the repository (#1080) is every commit, and past commits still carry what HEAD no longer does (#4183). `./dev.ps1 history-secrets` — run weekly by `.github/workflows/history-secrets.yml` (Mondays 03:00 UTC, and `workflow_dispatch`) — scans the whole history with `.gitleaks.toml` and compares the findings with `.gitleaks-history-baseline.txt`.

- **A finding outside the baseline turns the run red**, named by rule, file, line and commit; the value is never printed or stored (`--redact`, and only those four fields are kept).
- **The baseline is a list of fingerprints, not a gitleaks report**, because gitleaks' own baseline compares every field of a finding, author, e-mail and commit message included, and a usable report file would carry those into a public repository. A fingerprint is `commit:file:rule:line`, which the history already says. Measured 2026-11-23 on 8,795 commits: 7 findings, all `flowos-connection-string-password`, scan time 1m47s.
- **The burn-down** is `baselineRemaining` in the step summary and in the `history-secrets` artifact: it falls only when the commit holding a finding leaves the history (#4183).
- **Updating the baseline is a reviewed act:** `FLOWOS_HISTORY_BASELINE_WRITE=1 ./dev.ps1 history-secrets` rewrites the file, and the diff is what a reviewer reads. A shallow checkout refuses to scan instead of reporting a clean history.

## OpenSSF Scorecard (#12611, D)

`.github/workflows/scorecard.yml` runs [OpenSSF Scorecard](https://github.com/ossf/scorecard) on `main` after every push and
every Monday.
- **Where results go:** the Security tab, as code scanning alerts (SARIF), and the public Scorecard API.
- **No badge:** the README has none until the owner decides.
- **Publishing rules:** the workflow keeps to the rules the API sets for accepting results. They are listed in the file's
  header; a later edit that breaks one makes the API reject the run.

**First score, 2026-12-11: 7.1 / 10.** Measured with the Scorecard CLI v5.7.0 against the public repository, before the
workflow had ever run.

| Check | Score | Why, and what would raise it |
|---|---|---|
| Token-Permissions | 0 | One workflow-level write grant: `actions: write` in `actions-storage.yml`. Moved to its job in the same PR, which should bring the check to 10 on the first workflow run. |
| SAST | 0 | «0 commits out of 30 are checked with a SAST tool». CodeQL default setup was turned on at the flip, so the count rises as new PRs land with a CodeQL result. |
| Code-Review | ? (inconclusive) | «no human activity in the last 14 changesets». Agent PRs are opened by the daemon's app account (`AGENTS.md` → *Picking up work*), so the check finds no human reviewer. |
| Signed-Releases | ? (inconclusive) | No GitHub releases are published. |
| CII-Best-Practices | — | Passing on bestpractices.dev, [project 18003](https://www.bestpractices.dev/projects/18003) (#12624), badge in the README. The answers and their sources are in [`openssf-best-practices.md`](openssf-best-practices.md); Scorecard picks the badge up on its next run. |
| Fuzzing | 0 | FsCheck property tests over the two provider callback parsers (`CallbackPayloadPropertyTests`, #12624); Scorecard recognises `using FsCheck` in C#. They run in `ci` with the unit tests and found their first defect at once: an `amount` of `1e18` threw before the signature check. |
| Contributors | 3 | One organisation contributes. This changes only with outside contributors. |
| Security-Policy | 4 | «no linked content found». `SECURITY.md` links to the private reporting form with a relative path (`../../security/advisories/new`), and the check counts only an absolute URL or an e-mail address. The link is absolute since this PR. |
| Branch-Protection | 8 | One approving review is required, and code-owner review is not. Both are owner settings. |

Every other check scores 10: Binary-Artifacts, CI-Tests, Dangerous-Workflow, Dependency-Update-Tool, License, Maintained,
Packaging, Pinned-Dependencies, Vulnerabilities.

## Build provenance of the web image (#12611, F)

`image.yml` builds `ghcr.io/dmykhalchenko/flowos-web:<sha12>` on every push to `main`, then has
`actions/attest-build-provenance` sign a SLSA build-provenance attestation for the pushed digest.
- **What it records:** the repository, the workflow file and ref, the commit and the runner that built the image.
- **Signing:** Sigstore, with the workflow's own OIDC identity. No key or token is kept for it; the job holds
  `id-token: write` and `attestations: write`.
- **Where it is kept:** with the repository, and in GHCR next to the image.
- **Bound to the digest:** a tag that is moved later does not carry the attestation with it.

**Verify an image** (GitHub CLI 2.49 or later):

```bash
gh attestation verify oci://ghcr.io/dmykhalchenko/flowos-web:<sha12> \
  --repo DMykhalchenko/FlowOS \
  --signer-workflow DMykhalchenko/FlowOS/.github/workflows/image.yml \
  --source-ref refs/heads/main \
  --deny-self-hosted-runners
```

- **No login needed:** the package is public since 2026-12-11 (owner), so anyone can check an image. A
  login to GHCR is not needed and does not help. When the package was private, the agent's token got
  `MANIFEST_UNKNOWN` by digest and "denied access" by tag: GHCR answers "unknown" for a package the token
  cannot read.
- **The flags:** together they refuse an image that this workflow on `main`, on a GitHub-hosted runner, did
  not build. That includes an image built by hand, on a branch, or on a self-hosted runner.
- **Success:** the command exits 0. It prints the verified workflow and commit only in a terminal; in a
  script it prints nothing, so read the exit code, or add `--format json` for the verified fields.
- **First run, 2026-12-11:** the image of `b54fe0391157`
  (`sha256:0a1cee353dfa…`) verified with no login. It was signed by `image.yml@refs/heads/main` on a
  GitHub-hosted runner, with one transparency-log entry. Two controls were refused: `--source-ref` of
  another branch ("expected SourceRepositoryRef … got refs/heads/main"), and the image of an earlier
  commit, which has no attestation (HTTP 404).
- **Images before 2026-12-11:** built before this change, they have no attestation and fail verification.
  A promotion by digest can check one by the same command before it runs.

## Net posture after #2395

- Vulnerable dependencies: scanned continuously (Dependabot), **gated per-PR** (CI `audit`, #4209),
  reviewed per-PR for added or changed dependencies, licences included (dependency review, #12611), and
  on demand (`dev.ps1 security`). Unsuppressed findings: 0 as of 2026-08-19. The one advisory that was
  suppressed then (AngleSharp, `GHSA-pgww-w46g-26qg`, #3057) is fixed: HtmlSanitizer 11 resolves a patched
  AngleSharp, and the suppression and its test were removed on 2026-12-25.
- In-build SAST: the **whole** NETAnalyzers Security category at `warning` (`AnalysisModeSecurity=All`,
  #4207 — it was the default subset before), gated red in CI via #2394. Two rules carry file-scoped
  exceptions with their reasons in `.editorconfig`; neither is disabled globally.
- Container image OS layer: scanned on the staging-deploy path (not per-PR), **gated on CRITICAL**
  (0 as of 2026-08-19), HIGH visible but non-blocking (#4210, flowos-ops#1283/#1284).
- Running site: scanned by ZAP, Nuclei and testssl.sh on staging (#9892) — report always visible, a confirmed High/Critical fails; production is refused by the script.
- Documented gaps/follow-ups: CodeQL default setup is on since the repository went public (2026-12-11, #12542 item 10); xunit v2 deprecation;
  optional deeper SAST (Semgrep/SecurityCodeScan) if the baseline proves thin; a HIGH threshold for the
  image scan needs its own triage pass before it can gate.
