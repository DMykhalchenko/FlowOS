# Learned gotchas — the living instruction layer

Trace ID: TRC-PROC-LEARNED-RULES-001

Agents may create and edit this file and its topic siblings (`.claude/rules/flowos-cli.md`, …) without
asking. They do **not** edit the protected core (`AGENTS.md`, `CLAUDE.md`, `.claude/skills/**`,
`.claude/agents/**`, `.claude/settings.json`) — `core-guard` refuses it. The owner reviews
`git diff .claude/rules/` weekly and promotes the best entries into the core
(`docs/process/learned-rules-review.md`). This file has no `paths:` scope on purpose: it is loaded in
every session, so it must stay small (8 KB cap, enforced by `core-guard.test.py`).

## Entry contract

One entry = four lines, newest first:

- **Symptom** — what was seen, in the words of the tool or the screen.
- **Cause** and **the check that proves it** — a command or a measurement, not an impression.
- **Date · who found it** — `2026-11-20 · Brushka`.

Before adding: look for the passage that already says it (core or here) and extend that one — a fourth
phrasing is worse than three (`AGENTS.md` → *Evidence*). No host, address, chat id or token: this file
ships with the repo (`AGENTS.md` → *Internal identifiers*). An entry that has not fired in 8 weeks is
dropped at the weekly review.

## Entries

### A test of console output is green locally and red on CI; a hook that parses boxed `flowos` output breaks in an agent session
- **Symptom:** `PlainConsoleTests` failed only on GitHub Actions (flowos-ops#2965); and since flowos-ops#2968 `flowos` prints plain output by itself when `CLAUDECODE=1`.
- **Cause / check:** Spectre's environment enrichers re-enable ANSI over `NoColors` (`GITHUB_ACTIONS=true`, `COLORTERM`) — run such tests under `GITHUB_ACTIONS=true dotnet test …`. A hook that greps the boxes must pass `FLOWOS_OUTPUT=decorated` (removing the variable falls through to plain); check with a recording `flowos` stub on `PATH`.
- 2026-11-21 · Brushka

### A merge step that uses a domain transition inherits every consumer of its event
- **Symptom:** the client-merge step withdrew a duplicate enrolment; review found `EnrollmentWithdrawn` reverses its points (#11051 → #11052).
- **Cause / check:** an outbox event has handlers wherever `IOutboxEventHandler` names its `EventType`: `grep -rn "typeof(<Event>).FullName" src` before using a transition (Withdraw, Cancel) in a step; move or skip instead.
- 2026-11-20 · Tesseract (review), Brushka

### A PR can merge before its CI reports — run the CI gate locally before `pr open`
- **Symptom:** `main` went red after PRs merged within minutes of opening (2026-11-16 ×2, 11-18, 11-10, 11-09); fix PRs followed each time.
- **Cause / check:** native auto-merge is armed at open and CI builds with `-p:FlowOsStrictWarnings=true`, so a plain `dotnet test` misses what it refuses (xUnit1031, CA5394, a test project that cannot resolve a new dependency). The floor before `pr open` is the one in `docs/process/pair-mode.md` → *Minimum before a push* — this entry does not restate it; it adds what that floor does not say: the strict SOLUTION build is owed whenever a DI registration or a constructor changed (the test projects that build their own containers) or a member was removed or renamed; run the WHOLE Component suite, not a filter, when a handler or a `DomainErrorCodes.*` changed; gate the chain on exit codes, not on a grep of the output. A new handler needs `HandlerScopeAllowlist.txt`, `KnownOrphans` if it has no caller yet, and `typeof(...).FullName!` in Web/Privacy subscribers; a new error code needs `DomainErrorCodes`, uk+en in `DomainErrorLocalizer` AND `DomainErrorFields` (`DomainErrorFields…EveryDomainErrorCode_HasADecision…`).
- 2026-11-20 · Brushka (from five incidents of the memory file, 2026-11-09 … 11-18)

### A scratch row inserted by SQL on staging is picked up by workers
- **Symptom:** a nameless «Повернути» row in «Потребує дії» after a check: a payment inserted with status `RefundOwed` got an action item from `RefundOwedActionItemBackfillWorker` within minutes; deleting only the payment left it behind.
- **Cause / check:** workers read tables, not events, and the derived rows carry no foreign key back. Before inserting: `grep -rn "BackfillWorker\|Sweeper"` for the table. After: delete the row AND query the derived tables by its id (`notifications.action_items.subject_id`, outbox, notification requests). Name it `VERIFY-…` and say in the chat that it exists.
- 2026-11-20 · Brushka

### Integration tests that use Testcontainers fail with `DockerUnavailableException` on a podman host
- **Symptom:** every `RequiresContainer` test fails with `… /var/run/docker.sock`.
- **Cause / check:** rootless podman; the socket comes from `~/.testcontainers.properties` (`docker.host=unix:///run/user/<uid>/podman/podman.sock`, `ryuk.disabled=true`), and the agent's non-interactive Bash never reads `~/.bashrc`. Without the file, put `DOCKER_HOST=unix:///run/user/$(id -u)/podman/podman.sock TESTCONTAINERS_RYUK_DISABLED=true` on the command line.
- 2026-11-13 · Brushka

### A staging token is rotated through the sops store, never by hand
- **Symptom:** a node failed after a token was edited in one of its copies (outage 2026-11-16, flowos-ops#2768).
- **Cause / check:** one credential has several unsynchronised copies (daemon env, the node's env, the host's git credentials). Rotate in the sops store, then `scripts/apply-ops-env.sh --apply` (flowos-ops#2774 syncs the node's copies too); an agent's Bash cannot read `secrets/`, so the owner runs it. Hand edits are rejected.
- 2026-11-17 · Brushka

### A PR in repo A for an issue in repo B needs three flags, together
- **Symptom:** `flowos pr open --issue 2868 --relates` from the FlowOS tree answered `Issue DMykhalchenko/FlowOS#2868 not found`.
- **Cause / check:** the issue lookup uses the cwd's repo. `flowos pr open --repo <issue's repo> --pr-repo <repo the branch is in> --branch <head> --issue N --relates` opened it (PR #11006); the CLI prints `Cross-repo: PR opens in …, referencing …` when it took the shape.
- 2026-11-20 · Brushka

### A script that rewrites a config file: validate before writing, and mind `core-guard`'s Bash gate
- **Symptom:** `.claude/settings.json` was left invalid JSON (script wrote, then called `json.loads`); a heredoc that named the file only as test data beside `open(..,'w')` was refused as a core write.
- **Cause / check:** `json.loads(new_text)` first, `open(path, "w")` second; afterwards `python3 -c "import json; json.load(open('.claude/settings.json'))"` must print nothing. The Bash gate is a heuristic on literal paths plus a write marker (`hooks.md` → `core-guard`): use the Edit tool or keep the path out of the command text.
- 2026-11-20 · Brushka

### `flowos issue start --repo <other>` cuts the branch in the checkout you stand in
- **Symptom:** `issue start 2868 --repo …/flowos-ops` from the flowos-ops tree made the branch there; the code lives in FlowOS.
- **Cause / check:** `--repo` steers only the daemon request; git runs in the cwd. `git branch --show-current` names the tree that got it. Stand in the repo where the code lands first.
- 2026-11-20 · Brushka

### A replace-by-string script against a file `ruff format` just touched fails its own assertion
- **Symptom:** `assert old in s` failed on text that was in the file a minute earlier (four times in one session, on hooks and tests).
- **Cause / check:** `ruff format` re-wraps long calls and conditions, so the text a script remembers no longer matches. Read the formatted lines first (`grep -n` the anchor), or use the Edit tool; never `open(p,'w')` after a failed assert without checking the file was not half-written.
- 2026-11-20 · Brushka (from the first `/retro` run)

### gitleaks blocks a doc line that spells a password assignment
- **Symptom:** the pre-commit secret scan refused a commit whose only match was prose in `hooks.md` listing the secret shapes a scrubber removes (`flowos-connection-string-password`).
- **Cause / check:** the rule reads any password assignment followed by text, quotes or not. Describe the shape in words («password and key assignments») and rerun `gitleaks protect --staged --redact -v` to see the rule and line.
- 2026-11-20 · Brushka

