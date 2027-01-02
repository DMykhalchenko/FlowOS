# Instruction layer budget — what loads at every session start, and the plan to shrink it

Trace ID: TRC-PROC-INSTRUCTION-BUDGET-001

Research and measurement for flowos-ops#3107 (owner request 2026-11-23). Read 2026-11-25. **This note changes no instruction file.** `CLAUDE.md` / `AGENTS.md` are the protected core: what moves out of them, and where it is found, is the owner's decision (§4), made in the PR that carries the edit.

**Applied 2027-01-02 (#14146, owner decision).** `AGENTS.md` went from 101 KB to 49 KB. Every section kept its name and its rules in
the file, so nothing depends on a scoped rule that compaction would drop (the open question of §4.2); the reasons, measurements and
cases moved word for word to `docs/process/agent-rules/`. Its limit is now 50 KB (`docs/process/memory-hygiene.md`). `CLAUDE.md`
(§4.1) is not done. The numbers below are those of 2026-11-25.

## 1. What the official guidance says

Sources are the Claude Code docs pages named below, read 2026-11-25 through a fetch that summarises: the memory page was cut at about 40 000 of 55 000 characters and the best-practices page at about 39 900 of 52 200, so a point marked *(summary)* rests on the model-made summary of the unread rest, not on page text. No page shows a publication date; they cite Claude Code v2.1.277–v2.1.304.

| Question | What the docs say | Source |
|---|---|---|
| Size of the instruction file | Target **under 200 lines** per `CLAUDE.md`; longer files use more context and lower adherence; a warning appears at startup and in `/status` for an oversized one *(summary)*. Content: what Claude cannot find by reading the repository — test commands, undocumented decisions. | [memory](https://code.claude.com/docs/en/memory), [best practices](https://code.claude.com/docs/en/best-practices) |
| Imports (`@path`) | **Do not save context**: the imported file loads together with the importing one at launch. Depth limit four hops. | memory |
| `AGENTS.md` | Read natively only when no `CLAUDE.md` / `.claude/CLAUDE.md` / `CLAUDE.local.md` exists above the working directory (v2.1.277+); otherwise it is read through an `@AGENTS.md` import — which is what this repository does. | memory |
| Rules without `paths:` | Load at launch with the same priority as `.claude/CLAUDE.md`. | memory |
| Rules with `paths:` | Load when Claude reads, writes or edits a matching file (a read-like Bash command on one file counts). **Not kept across compaction**: they reload when a matching file is touched again — a rule that must persist drops `paths:` or sits in the root `CLAUDE.md`. | memory, [context window](https://code.claude.com/docs/en/context-window) |
| Nested `CLAUDE.md` | Not loaded at launch; loaded when a file in that directory is touched. | memory |
| Skills | Only their descriptions are in context at the start; the body loads when the skill is used and then stays. Re-attached after compaction up to **5 000 tokens per skill, 25 000 in total**. SKILL.md body under 500 lines is the authoring checklist. | [skills](https://code.claude.com/docs/en/skills), context window, [authoring](https://docs.claude.com/en/docs/agents-and-tools/agent-skills/best-practices) |
| Subagents | Their own context window; the parent gets a summary. The descriptions of all non-built-in subagents together over 15 000 tokens raise a startup warning. | [sub-agents](https://code.claude.com/docs/en/sub-agents) |
| Rules that must always hold | A hook, a deny rule or a managed setting, not `CLAUDE.md`: it is guidance, and repeated emphasis in it is a sign the rule belongs in a hook. | best practices |
| `/clear` | Between unrelated tasks, because the next task then does not pay for old history. | best practices |

**Could not be confirmed:** the 4 MiB launch limit and the exact wording of the startup warning *(both summary)*; whether the 200-line target counts imported text; the illustrative token figures of the context-window page (`CLAUDE.md` 1 800 tokens in its sample) are a sample, not a limit.

## 2. What this repository loads at every session start

Bytes measured on `main` 2026-11-25; tokens are bytes / 4 (the estimate `compact-skill-guard` uses), so read them as an order of magnitude.

| Always loaded | Bytes | ≈ tokens | Lines |
|---|---:|---:|---:|
| `AGENTS.md` (imported by `CLAUDE.md`) | 97 885 | 24 500 | 611 |
| `CLAUDE.md` | 21 061 | 5 300 | 175 |
| `.claude/rules/learned-gotchas.md` | 8 219 | 2 050 | 75 |
| `.claude/rules/learned-patterns.md` | 7 252 | 1 800 | 55 |
| `.claude/rules/flowos-cli.md` | 1 983 | 500 | 12 |
| **Total before any task** | **136 400** | **≈ 34 100** | |

The docs' target is 200 lines for the one file; the two instruction files are **786 lines** between them, 3.9 times that, before the three living rules files. (`MEMORY.md` of the user's own auto-memory is outside the repository and has its own budget, `docs/process/memory-hygiene.md`.)

Path-scoped, therefore **not** in the start: `hooks.md` 101 299 B, `config-audit.md` 22 893 B, `learned-tests-and-build.md` 11 305 B, `learned-web-ui-traps.md` 10 040 B, `learned-web-verify.md` 9 952 B, `learned-web-assets-and-render.md` 4 535 B, `time-and-clocks.md` 2 812 B, `pr-chaining.md` 2 590 B. The mechanism is used where it was applied; what is missing is its use on the two large files.

### By section (the largest, `##` headings)

| `AGENTS.md` section | Bytes | ≈ tokens | Needed in |
|---|---:|---:|---|
| Implementation Lifecycle | 14 478 | 3 619 | every task that ends in a PR — but its commit-hook and CI-topology paragraphs are tooling detail |
| Team chat (Slack) | 11 730 | 2 932 | the watch recipe: every session; topics table, threads, `--mine`: only when sending |
| Tooling, Build & Deploy | 9 716 | 2 429 | reference — the `flowos-tooling` skill already carries the command tables |
| Development Rules | 9 214 | 2 303 | every code task (the tenancy table is long: 4 scopes and 8 marker-less roots) |
| Production | 7 730 | 1 932 | any session that could touch staging or prod |
| GitHub access — route by operation type | 7 491 | 1 872 | any `gh` / `flowos pr` use |
| Evidence | 7 034 | 1 758 | every session (short, high value per byte) |
| Architecture Rules | 6 603 | 1 650 | domain / module work only |
| How to Start Any Task | 6 037 | 1 509 | every session |
| Testing and Quality | 3 204 | 801 | code tasks |
| the other nine sections | 11 700 | 2 900 | mixed |

| `CLAUDE.md` section | Bytes | ≈ tokens | Needed in |
|---|---:|---:|---|
| Session Memory and Bootstrap | 9 708 | 2 427 | the watch recipe and the one-monitor ruling: every session; the rest is reference |
| UI Development | 3 463 | 865 | `src/Web/**` work only |
| Subagents | 2 915 | 728 | when delegating |
| Skills — Lifecycle Mapping | 2 187 | 546 | reference |
| Guardrail & Context Hooks | 1 490 | 372 | pointer only |

Rough split: of the 34 100 tokens, what **every** session needs (session start, the watch, Evidence, the lifecycle spine, forbidden actions, the credentials and `flowos`-first rules) is of the order of 8 000–10 000; the rest is for one kind of work. That is an estimate from reading the headings, not a measurement of use — the measurement that would settle it is the `InstructionsLoaded` log (`instructions-loaded-log`) plus which sections sessions actually cite, which nobody has run.

## 3. What reads these files (the check before anything is cut)

A move or deletion has to keep every text a hook or test reads. The set, from `git grep -l "AGENTS.md\|CLAUDE.md"` over `tests/**/*.cs`, `.claude/hooks/*.py`, `scripts/**` on 2026-11-25:

- **hooks** (name the file in their text, or read a section): `board-gate`, `canon-remind`, `core-guard`, `flowos-edit-guard`, `flowos-first-guard`, `grant-check`, `notify-attention`, `pending_reviews`, `retro-improve`, `retro-nudge`, `truncation-warn`, `watch-gate`, and the tests `context-surface`, `instructions-loaded-log`, `core-guard`, `flowos-edit-guard`, `flowos-first-guard`, `grant-check`;
- **tests**: `LightCiScopeSkippedSuitesDoNotReadDocumentationTests`, `NoTestReadsALivingRulesFileTests`, `ArchitectureComplianceTests`, `PlatformScopeRatificationGuardTests` (reads the marker-less aggregate table of `AGENTS.md` → *Development Rules*), `TrustWeightConfigGovernanceGuardTests`, the guard on the technology claims of the docs (named in a docs-tests file of `tests/Architecture`; its own name is left out here because that guard reads this very note), `OrphanedHandlerGuardTests`, `MigrationSqlDoesNotCrossModuleSchemaGuardTests`, `CatalogueContractBoundaryTests`, `TrustLedgerGuardTests`, `HandlerScopeGuardTests`, and `scripts/tooling/ci-scope.ps1`.

Most of those only *name* the file in a message or a comment (`ci-scope.ps1` and `NoTestReadsALivingRulesFileTests` among them — read on 2026-11-25). The one found to **parse** `AGENTS.md` is `PlatformScopeRatificationGuardTests` (the marker-less aggregate table of *Development Rules*, line 59 of the test); it is the one a move can break. The other test files in the list were not opened one by one, so a second parser among them is not excluded — the full Architecture run below is what settles it. The check for any edit of the core: run the whole Architecture project and every `.claude/hooks/*.test.py`, and `git grep` each heading that is moved.

## 4. Proposal (owner's decision; nothing here is applied)

**4.1 `CLAUDE.md` to pointers (about 175 → under 100 lines).** Keep: the import, the coordination-watch recipe and the one-monitor ruling (they are session-start rules), the protected-core paragraph and the heredoc/backtick rule. Move the rest to places that load with their context:
- *UI Development* (865 tokens) → `.claude/rules/ui-development.md` with `paths: src/Web/**, docs/ui/**` (the `frontend-ux` skill already carries most of it);
- *Subagents* and *Skills — Lifecycle Mapping* (1 270 tokens) → the `flowos-tooling` skill, with a one-line pointer;
- the long bootstrap bullets of *Session Memory and Bootstrap* (about 1 500 tokens) → `docs/process/` with one line each in `CLAUDE.md`.
Net, about 3 000 tokens out of every session start.

**4.2 `AGENTS.md`.** It is the canonical rule source and an import, so it costs at launch whether it is imported or not (§1); the lever is to stop importing the reference parts and import only the spine. A section moves only to a **scoped rule or a document it already names**, and `AGENTS.md` keeps a pointer line, so `git grep` of the heading still finds a landing place. Candidates, largest first, none decided:
1. *Team chat (Slack)* topic/thread tables and *GitHub access* detail (about 3 500 tokens) → a `docs/process` page, kept: the receiving-coordination protocol;
2. *Implementation Lifecycle* — the CI-topology and pre-commit paragraphs (about 2 000 tokens) → `docs/process/quality-gates.md`, kept: the five-step sequence and the stack rules;
3. *Architecture Rules* (1 650 tokens) → `.claude/rules/architecture.md` scoped to `src/**`, `docs/architecture/**`, `docs/domain/**` — **but** the marker-less table is parsed by `PlatformScopeRatificationGuardTests` and compaction drops a scoped rule (§1), so its invariants (tenancy) stay in `AGENTS.md`;
4. *Tooling, Build & Deploy* → the `flowos-tooling` skill (skills survive compaction up to the budget).
The target the docs give is 200 lines for `CLAUDE.md`; `AGENTS.md` at 611 lines needs a decision of how far to go, because each moved section is one more place an agent must know to open. **Open question for the owner:** is a scoped rule that is gone after compaction acceptable for the sections above, or must they stay always-loaded (the docs' own answer for a rule that must persist)?

**4.3 Not changed by this note:** no text was deleted, and no test or hook was edited.

## 5. The scout rule at the start of a stack — status

Asked: the trigger sits where a layer starts, says which layers qualify, and is measured with the `stage-hint` counters of flowos-ops#3076.

- **Where it fires.** Not in a file: `stage-hint.py` prints it from two moments, after a successful `flowos issue start … --stack N` («Stack declared. When you start writing layer 1, start the scout for layer 2 in the SAME turn … Not for a one-PR task, a layer whose design is still open, or one whose next step is a product question») and after `flowos pr open … --stack k/n` («Layer k/n is open. If layer k+1 is decided and you have not started the layer-scout for it, start it now …»). The second is the late one the issue complains about; the first is at the start. Both were observed in the session of 2026-11-25 (three-layer stack of flowos-ops#3139).
- **What the hook is not.** The text says «the SAME turn» but a hook cannot start the agent; a `PostToolUse` message the agent reads is still advice. The rule file `pr-chaining.md` stays path-scoped (`docs/process/pair-mode.md`, `layer-scout.md`), so its longer text is in context only when one of those is opened; the hint carries the part that matters (when, and when not).
- **Counters** (`python3 .claude/hooks/stage-hint.py --report`, one host, read 2026-11-25): stacks declared 1, reminders spoken 3, scouts started in the sessions that declared a stack 2, in other sessions 2. There is **no «before»**: the counter shipped with the hook, so the comparison the issue asks for can be made only from now — rerun the report after the next stacks and set it beside these numbers. One session cannot say whether the reminder or the owner's chat message caused a start (a scout was started today after the owner wrote «не забывай про скаут агента»).
- **Not found worth changing now:** moving the trigger into `CLAUDE.md` would put it in every session, which §2 argues against. If the later counters show reminders spoken and no scouts started, the next step is to make `flowos issue start --stack` print the line itself (flowos-ops CLI), so it does not depend on the agent having the hook.
