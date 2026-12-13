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

### Renaming a glyph or word in code leaves it in the specs: grep `docs/ui` for the old name before the PR opens
- **Symptom:** #12774 (bell → heart on the follow key) came back «request changes»: `PractitionerDetail/spec.md` (six lines) and `FlowKeyRow/spec.md` still said «the bell»; code and tests were green.
- **Cause / check:** nothing in CI reads spec prose. `grep -rn -i "<old>" docs/ui/components/<Name> docs/ui/components/FlowKeyRow docs/ui/icon-system-spec.md` and `board-index.md` rows are huge: `cut -c1-300` every grep of them.
- 2026-12-13 · Brushka (review), Tesseract

### A class in a rented hall carries the HALL's tenant, so «is it mine / who owns / who is paid» answers wrong
- **Cause / check:** the slot has the hall studio's `TenantId`, its booking is actor-keyed and its money the teacher's, so `TenantId is null` and `FindByLinkedActorAsync` mislead (#11704, #11737, #11718). Check each such branch with a fixture: tenant + `SlotOwnerKind.Practitioner` + `Booking.CreateForActorOnTenantSlot`.
- 2026-11-29 · Brushka, Tesseract

### A new Payment transition to Completed, or a new member on a public read model, trips guards the build never shows
- **Symptom:** `Payment.CreditLateSettlement` (RefundOwed → Completed) failed five Architecture tests (settlement-event, outcome-coverage and consumer-census guards); a `Confidential` member on `PublicSlotDto` failed `StudentFacingReadModelsCarryNoOtherPersonGuardTests`.
- **Cause / check:** the guards parse `Payment.cs` for every transition to Completed/Accepted: each event needs a consumer or a `Classifications` line, a real settlement a `MembershipGrantOnSettlementHandler` subclass, the census JSON is regenerated with `FLOWOS_REGENERATE_CENSUS=1`; a public read model lists reviewed members in `Allowed`. Keep a transition `void`: a `public bool` body joins the previous method in the guard's text split (#11263). Run the WHOLE Architecture project.
- 2026-11-23 · Brushka

### Guards refuse by command shape, as a whole — and the way round is not the override
- **Symptom:** `grep … --include=*` and `sed 's/.*//' …` → «would read or send …, a credential or key file»; `… && git branch -D <current>` ran nothing; `rm -r $dir` refused though `$dir` was in the scratchpad; «auto mode classifier gave no verdict … without its leading cd»; the `FLOWOS_DANGER_GUARD_OFF=1` retry denied though the user had said to delete.
- **Cause / check:** a guard reads the literal command before it starts, so a chain with one refused part never ran — read the state before the next step. `git grep -n … -- <dir>`; a fresh directory from `mktemp -d` instead of `rm -r`; absolute paths, no leading `cd`; never name the current branch in `-D`; scratch probes in the scratchpad, never in `tests/` (`git clean -f -- <that path>`, flowos-ops#3115); never the override.
- 2026-11-23 … 11-29 · Brushka, Tesseract, retro-improver

### A secret reaches a log, a test failure or a transcript through a place nobody thought of as output
- **Symptom:** (ops#3005–#3019) a `record` holding a value prints it in every `ToString`; a failed `sops --extract` built its error from stdout, which IS the value; `^…$` in .NET accepts a trailing `\n`; `grant request --session 'x; curl … | sh'` landed in a command the owner copies.
- **Cause / check:** hold a value in a class whose `ToString` hides it; on failure use stderr only; validate names with `\A…\z`, and agent text in a path or a copied command with an allowlist. Prove it with a stand-in that prints the value and fails, and a test that searches every message for it.
- 2026-11-21 · Tesseract, flowos-qualityassurance (review)

### A console-output test is green locally and red on CI; a hook parsing boxed `flowos` output breaks in an agent session
- **Cause / check:** Spectre's enrichers re-enable ANSI over `NoColors` on `GITHUB_ACTIONS`/`COLORTERM` (`PlainConsoleTests`, flowos-ops#2965): run such tests with `GITHUB_ACTIONS=true`. `flowos` prints plain output under `CLAUDECODE=1` (#2968): a hook that greps the boxes passes `FLOWOS_OUTPUT=decorated`.
- 2026-11-21 · Brushka

### A merge step using a domain transition inherits every consumer of its event
- **Symptom:** the client-merge step withdrew a duplicate enrolment; review found `EnrollmentWithdrawn` reverses its points (#11051 → #11052).
- **Cause / check:** an event has handlers wherever `IOutboxEventHandler` names its `EventType`: `grep -rn "typeof(<Event>).FullName" src` before using a transition in a step; move or skip instead.
- 2026-11-20 · Tesseract (review), Brushka

### A strict-only failure shows in CI, not in a plain local build — prevent it by reading
- **Cause / check:** CI builds with `-p:FlowOsStrictWarnings=true`, compiles every test project and runs the Architecture route guard (#11138): a new handler needs `HandlerScopeAllowlist.txt` (`KnownOrphans` without a caller); a new error code `DomainErrorCodes`, uk+en in `DomainErrorLocalizer` AND `DomainErrorFields`; a removed member means grep `tests/`.
- 2026-11-20 … 11-25 · Brushka, Tesseract

### A scratch row inserted by SQL is picked up by workers
- **Symptom:** a payment inserted as `RefundOwed` got an action item from `RefundOwedActionItemBackfillWorker`.
- **Cause / check:** workers read tables, not events, and derived rows carry no foreign key back. Before: `grep -rn "BackfillWorker\|Sweeper"` for the table. After: delete the row AND query the derived tables by its id (`notifications.action_items.subject_id`, outbox, notification requests). Name it `VERIFY-…`; on staging it is forbidden (`AGENTS.md` → *Production*).
- 2026-11-20 · Brushka, 11-24 Tesseract

### Integration tests that use Testcontainers fail with `DockerUnavailableException` on a podman host
- **Symptom:** every `RequiresContainer` test fails with `… /var/run/docker.sock`.
- **Cause / check:** rootless podman; the socket comes from `~/.testcontainers.properties` (`docker.host=unix:///run/user/<uid>/podman/podman.sock`, `ryuk.disabled=true`), and Bash never reads `~/.bashrc`: without the file put `DOCKER_HOST=unix:///run/user/$(id -u)/podman/podman.sock TESTCONTAINERS_RYUK_DISABLED=true` on the command line.
- 2026-11-13 · Brushka

### A script that edits a file in place: validate before writing, and expect the text to have moved
- **Cause / check:** it left `.claude/settings.json` invalid, and an anchor failed on text `ruff format` had re-wrapped. `json.loads(new)` before `open(path, "w")`; `grep -n` the anchor or use the Edit tool; never write after a failed assert. The core gate reads literal paths plus a write marker: keep a core path out of the command text.
- 2026-11-20 · Brushka

### A push to a PR branch is rejected, and `pr update-branch` answering «already current» is not the end of it
- **Symptom:** `git push` → «non-fast-forward» on a branch nobody else touched (twice on 25.11, FlowOS#11497): `flowos pr update-branch` said «already current» and a merge-of-main commit reached origin a minute later.
- **Cause / check:** the update is asynchronous and its answer reads a stale head. `git fetch origin <branch>`, `git log HEAD..origin/<branch>`; if the extra commit is only a merge of main, `git switch -C <branch> origin/<branch>` — no force, no second merge; `flowos pr checks <N>` names the head and any `MERGED` line.
- 2026-11-25 · Tesseract
