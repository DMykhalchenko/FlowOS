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

### A bind-mounted key file that was missing at container start is an EMPTY DIRECTORY, and a passing deploy does not show otherwise
- **Symptom:** the daemon's `secrets propose` died in sops: «failed to load age identities … SOPS_AGE_KEY_FILE», no key loaded at all (flowos-ops#3049).
- **Cause / check:** compose mounts the host's `keys.txt` as `/run/age/keys.txt`; absent at start, the engine made a directory (Jun 29). `ls -ld` the host path, and `podman exec <daemon> ls -ld /run/age/keys.txt`. Deploys passed meanwhile: the apply scripts decrypt on the operator's machine, not in the daemon.
- 2026-11-21 · owner (measured), Tesseract

### A secret reaches a log, a test failure or a transcript through a place nobody thought of as output
- **Symptom:** found in review of flowos-ops#3005–#3019: a `record` that holds a value prints it in every `ToString` and assertion message; a failed `sops --extract` built its error from stdout, which IS the value; `^…$` in .NET accepts a trailing `\n`, so the key name `WEB_TOKEN\n` passed validation; `grant request --session 'x; curl … | sh'` put that text into the `mint` command the owner copies from the chat.
- **Cause / check:** hold a value in a class whose `ToString` hides it; on failure use stderr only, scrubbed of what stdout held; validate names with `\A…\z`, and any text an agent supplies that lands in a path, a branch or a copied command with the allowlist the real consumer uses (`IsToken`) — a length check is not a charset check. Prove each with a stand-in that prints the value and fails, and a test that searches every message, event payload and `ToString` for it; a stand-in sops misses a wrong flag — run the real one (`RequiresSopsFact`; CI skips it → flowos-ops#3007).
- 2026-11-21 · Tesseract, flowos-qualityassurance (review)

### A test of console output is green locally and red on CI; a hook that parses boxed `flowos` output breaks in an agent session
- **Symptom:** `PlainConsoleTests` failed only on GitHub Actions (flowos-ops#2965); `flowos` prints plain output when `CLAUDECODE=1` (#2968).
- **Cause / check:** Spectre's environment enrichers re-enable ANSI over `NoColors` (`GITHUB_ACTIONS`, `COLORTERM`): run such tests with `GITHUB_ACTIONS=true`. A hook that greps the boxes must pass `FLOWOS_OUTPUT=decorated`; check with a recording `flowos` stub on `PATH`.
- 2026-11-21 · Brushka

### A merge step using a domain transition inherits every consumer of its event
- **Symptom:** the client-merge step withdrew a duplicate enrolment; review found `EnrollmentWithdrawn` reverses its points (#11051 → #11052).
- **Cause / check:** an outbox event has handlers wherever `IOutboxEventHandler` names its `EventType`: `grep -rn "typeof(<Event>).FullName" src` before using a transition (Withdraw, Cancel) in a step; move or skip instead.
- 2026-11-20 · Tesseract (review), Brushka

### A PR can merge before its CI reports — run the CI gate locally before `pr open`
- **Symptom:** `main` went red five times in 11-09…18 after PRs merged within minutes of opening.
- **Cause / check:** auto-merge is armed at open and CI builds with `-p:FlowOsStrictWarnings=true`, so a plain `dotnet test` misses what it refuses (xUnit1031, CA5394, a test project that cannot resolve a new dependency). Beyond `docs/process/pair-mode.md` → *Minimum before a push*: the strict SOLUTION build when a DI registration or a constructor changed or a member was removed or renamed; the WHOLE Component suite, not a filter, when a handler or a `DomainErrorCodes.*` changed; gate the chain on exit codes, not a grep. A `tests/UI` change needs the WHOLE Architecture project (its route guard reads every `/account|me|admin/…` string, API endpoints too: #11138). A new handler needs `HandlerScopeAllowlist.txt`, `KnownOrphans` if it has no caller yet, `typeof(...).FullName!` in Web/Privacy subscribers; a new error code needs `DomainErrorCodes`, uk+en in `DomainErrorLocalizer` AND `DomainErrorFields`.
- 2026-11-20 · Brushka, Tesseract

### A scratch row inserted by SQL on staging is picked up by workers
- **Symptom:** a nameless «Повернути» row in «Потребує дії»: a payment inserted as `RefundOwed` got an action item from `RefundOwedActionItemBackfillWorker`; deleting only the payment left it.
- **Cause / check:** workers read tables, not events; derived rows carry no foreign key back. Before: `grep -rn "BackfillWorker\|Sweeper"` for the table. After: delete the row AND query the derived tables by its id (`notifications.action_items.subject_id`, outbox, notification requests). Name it `VERIFY-…`, say so in the chat.
- 2026-11-20 · Brushka

### Integration tests that use Testcontainers fail with `DockerUnavailableException` on a podman host
- **Symptom:** every `RequiresContainer` test fails with `… /var/run/docker.sock`.
- **Cause / check:** rootless podman; the socket comes from `~/.testcontainers.properties` (`docker.host=unix:///run/user/<uid>/podman/podman.sock`, `ryuk.disabled=true`); Bash never reads `~/.bashrc`. Without the file: `DOCKER_HOST=unix:///run/user/$(id -u)/podman/podman.sock TESTCONTAINERS_RYUK_DISABLED=true` on the command line.
- 2026-11-13 · Brushka

### A staging token is rotated through the sops store, never by hand
- **Symptom:** a node failed after a token was edited in one of its copies (outage 2026-11-16, flowos-ops#2768).
- **Cause / check:** one credential has several unsynchronised copies (daemon env, the node's env, the host's git credentials). Rotate in the sops store, then `scripts/apply-ops-env.sh --apply` (flowos-ops#2774 syncs the node's copies too); an agent's Bash cannot read `secrets/`, so the owner runs it. Hand edits are rejected.
- 2026-11-17 · Brushka

### A PR in repo A for an issue in repo B needs three flags, together
- **Symptom:** `flowos pr open --issue 2868 --relates` from the FlowOS tree answered `Issue DMykhalchenko/FlowOS#2868 not found`.
- **Cause / check:** the issue lookup uses the cwd's repo. `flowos pr open --repo <issue's repo> --pr-repo <repo the branch is in> --branch <head> --issue N --relates` opened it; the CLI prints `Cross-repo: PR opens in …, referencing …` when it took the shape.
- 2026-11-20 · Brushka

### A script that edits a file in place: validate before writing, and expect the text to have moved
- **Symptom:** `.claude/settings.json` left invalid JSON (written, then `json.loads`); `assert old in s` failed on text there a minute earlier (`ruff format` re-wraps); a heredoc naming a core file beside `open(..,'w')` was refused as a core write.
- **Cause / check:** `json.loads(new_text)` first, `open(path, "w")` second; `grep -n` the anchor or use the Edit tool; never write after a failed assert. The Bash gate reads literal paths plus a write marker (`hooks.md` → `core-guard`): keep the path out of the command text.
- 2026-11-20 · Brushka


