---
name: retro
description: The per-session retrospective in one pass before a /clear or at the end of a session — answer the retro questions, act on each answer, tidy memory, write the hand-off. Invoked as /retro. The macro, end-of-cycle half is /garden.
---

# Retro — the micro-revision

One to two minutes. You are the working agent judging your own session, so be plain and specific. **You cannot clear your own context**: `/clear` is the owner's command, and the last step asks for it.

1. **Questions.** Run `python3 .claude/hooks/retro-nudge.py --questions` and answer them in a few lines. They live only there (the Stop hook asks the same ones), so this skill never copies them.
2. **Act on each answer**, one destination each: a lesson about the repo → `.claude/rules/learned-gotchas.md` (entry contract in its header; extend a passage that already says it); a tooling or process gap → an ops issue on flowos-ops labelled `self-improve` plus one category `cli-gap` / `instruction-gap` / `tool-bug` (`AGENTS.md` → *Tooling*); personal or in-flight state → the memory file. Never edit `CLAUDE.md`, `AGENTS.md`, a skill or `settings.json` from here — that is the owner's word (`core-edit:ok`).
3. **Memory.** Take the closed ticket out of `MEMORY.md`, add the fresh findings under `## Recent Findings` as one-line pointers (`docs/process/memory-hygiene.md`). If `MEMORY.md` or a rules file is over its limit, or the ops backlog holds five findings of one kind, run `/garden` instead of stopping here.
4. **Hand-off.** `python3 .claude/hooks/handoff.py write --next "<one line>"` — branch, PR, uncommitted files and the next step reach the next context.
5. **Ask the owner for `/clear`**, in one sentence, naming what is in the hand-off. Nothing to record is a valid answer to step 1; say so in a line and still do 3–5.
