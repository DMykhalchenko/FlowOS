# Reading a run's result — moved verbatim from `flowos-build` SKILL.md (FlowOS#10816)

The skill was 19.3 KB, a few hundred bytes under the ~5k-token budget Claude Code re-attaches after a compaction (`compact-skill-guard`, #4713); any growth would have started losing its tail. These three sections are about interpreting a finished run, not about starting one, so they moved. Text unchanged.

## The CI summary document

Every stage also writes `artifacts/ci-summary.json` (`FLOWOS_CI_SUMMARY_PATH` overrides the path), on a failed run too: the same facts as the step table and the test report, as one machine-readable document, so a reader that is not a person (the daemon building a chat card, a dashboard) takes them from the run instead of scraping a log. It carries `schemaVersion` (adding a field keeps it, changing one raises it), the stage and change scope, the run's GitHub identifiers (repository, run id and attempt, ref, `sha` (for a pull request GitHub's test merge), `headSha` (the head a check names; `FLOWOS_CI_HEAD_SHA`, null when not told), pull request number, run URL), every step (seconds, status, checked/failed, and the reason a failed step gave), and, when tests ran, the totals, every assembly, the **failing tests** (name, outcome, a one-line message, the first stack frame under the repository root as `path:line`; capped at 50 with `failuresTruncated`) and the ten slowest tests. The GitHub job summary renders the same data: failing tests first, then slowest assemblies and slowest tests.

`.github/workflows/ci.yml` uploads the document as the `ci-summary` artifact on every run (14 days) and the TRX files as `test-results-trx` only when the run failed (7 days): a TRX of the container-backed assemblies is tens of megabytes, and an artifact quota is shared by every pull request. Both uploads use the first-party `actions/upload-artifact`, pinned to a commit like the other actions; no third-party action is used for reporting.

## Reading a run's result — a green is not a suite

A gate's exit code answers the question the gate asked, which is rarely the one you are about to report (`AGENTS.md` → *Evidence*). Concretely, on this repo:

- **`fast` exits 0 having only BUILT.** No test runs in it at all. Grep the log for an actual `Passed! - Failed: 0, Passed: N` line before claiming a suite ran — absence of `[FAIL]` is not presence of a pass. `fast` also builds **Debug without `-warnaserror`**, so a `CS8625` that fails CI passes here; run `dotnet build <testproj> -warnaserror` before pushing new code in a test project.
- **The exit code discriminates in ONE direction.** Non-zero proves something went wrong; zero proves nothing. Observed 2026-08-06: `pwsh ./dev.ps1 ci` exited **0** with `dotnet format --verify-no-changes` failing inside it — a step that emits neither `Passed!` nor `Failed!`. After any `ci` run, read the stage lines and the tail, not `$?`:
  `grep -aE "Stage |==>|Failed!|error [A-Z0-9]+" <log> | tail`
- **A filter that matches nothing prints no verdict at all** — not a green `Passed! … Passed: 0`, which is what most people expect. Measured on two hosts and two runners: `--filter FullyQualifiedName~ZzzNoSuchTestExists` emits `A total of 1 test files matched the specified pattern.` and then **nothing**, exit **0**. Read as "the project does not exist" once already; it existed.
- **A PIPE replaces the exit code with the last stage's.** `dotnet build … | tail -25` reports **`tail`'s** status, and `tail` always succeeds — so a failed build is announced as **exit 0**, by the shell and by the agent harness alike. Observed twice in one session on 2026-08-06: two `Build FAILED` runs (a Razor parse error) both surfaced as exit 0, and only reading the log found them; a third, written as `… > log 2>&1; echo "EXIT=$?"`, reported the failure correctly. The inverse also bites and is more confusing because nothing is wrong: a trailing `grep -c error` exits **1** when the count is **0**, so a clean build reports failure. **Redirect to a file and echo `$?` on its own**, or read the log — never let a build's verdict travel through a pipe.
- **126/127 mean the tool never ran** — `dev.ps1` has no exec bit on some hosts, so `./dev.ps1 ci` yields `Permission denied`, exit 126, an empty log, and a companion `grep -c '[FAIL]'` of `0` that is indistinguishable from a clean run. Invoke it as **`pwsh ./dev.ps1 …`**.
- **`--no-build` runs the assembly compiled from the PREVIOUS tree.** After any rebase/merge/checkout that alters source, rebuild — file-scanning guards (touch-target, token-allowlist, page-spec-route) read source off disk and throw `FileNotFound` on files a stale test list still names. A test *count* that differs from a known-good baseline (302 vs 361) is the tell.

## "Is this mine?" — vary exactly one thing, and read the count

Two different disputes hide under one question, and they need **opposite** controls. Pick by what is in doubt.

**"Is it my commit, or was it already broken?" → one host, two commits.** Same machine, same noise, only the code differs:

```bash
git worktree add /tmp/base origin/main && cd /tmp/base && pwsh ./dev.ps1 ci
```

Then the same full run on your branch and compare **counts**, not impressions (`7/3` against `7/3` settled a `main.red` ownership dispute in two minutes). The separate worktree is not optional: the first attempt did a `checkout` in the shared tree, the run returned **empty output, and empty output reads exactly like a result**. Drop it with `git worktree remove /tmp/base`.

**"Is it the code, or is it my machine?" → one commit, two hosts.** Here an identical host is useless — the second host *is* the instrument. A peer's 147 Component failures were pinned this way: the same `3830d3ff`, a second host, `57/57` against their `32/57`, then `1367/1367` against `147` — and the cause was finally named by varying **only the culture** on one host, `LANG=uk_UA.UTF-8` turning 0 failures into exactly their 147 (FlowOS#3717).

Both forms share one precondition: **confirm the same tests ran before comparing verdicts.** The denominator does it — `57` on both hosts, `1367` on both runs. A comparison against a different denominator is two measurements of two things.
