---
name: garden
description: Consolidate what the pair learned — sort raw findings to their destination, compress memory and rules, get the change reviewed. Run when a nudge offers it, before a /clear on a long session, or at the end of a sprint. Invoked as /garden [focus…].
argument-hint: "[focus…]"
---

# Garden — consolidate and compress

Arguments: `$ARGUMENTS` (a focus, optional). The macro level of the self-improvement loop: accumulation happens while you work (`retro-nudge`, the hand-off, `learned-*.md`); this is the end of the cycle. The per-session half is `/retro`. Rules, budgets and triggers: `docs/process/memory-hygiene.md` — read it once, do not copy it here.

## 1. Collect (read, change nothing yet)
`MEMORY.md` (`## Recent Findings`, current blockers) · the known-gaps section of `.claude/rules/flowos-cli.md` when it exists · `.claude/rules/learned-*.md` · the proposals of the retro-improver (`$TMPDIR`, flowos-ops#2876) · open ops issues labelled `self-improve`.

## 2. Sort — every finding leaves the buffer for exactly ONE place
- **Tool code** (a `flowos` flag, a seed, a script): file or update an ops task. Do not cure with a prompt what code can fix.
- **`.claude/rules/*.md`**: a lasting pattern, a rule or a workaround both agents need. A trap with a symptom → `learned-gotchas.md`; a pattern that held more than once → `learned-patterns.md`; one tied to a surface → its scoped topic file.
- **`CLAUDE.md` / `AGENTS.md` / a skill**: only when the working process of the pair itself changed. It is core: the owner's `core-edit:ok` and the partner's review first.
- **Delete**: already fixed in the tool, or no longer true. Remove it from the rules file AND from memory.

## 3. Compress before saving
Merge three similar entries into one. Rewrite a story («we tried X, Y failed») as cause → action. Before adding anything look for the passage that already says it and extend that one. Keep to the budgets in `memory-hygiene.md` → Limits.

## 4. Review by the partner
- **Repo files** (`.claude/rules/`, docs): a normal PR; the partner reads `git diff` for lost context and for rules that became too abstract.
- **`MEMORY.md`** is per user, outside the repository, so there is no diff: post a before/after of what you removed, merged and moved (a few lines) in the chat or the PR body, and the partner objects there. Memory is the author's own; the review covers what moved INTO the repo.

Finish with `python3 .claude/hooks/handoff.py write --next "<one line>"`, then ask the owner for `/clear` — you cannot clear your own context.
