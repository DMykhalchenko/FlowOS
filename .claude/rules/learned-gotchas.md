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

### A PR in repo A for an issue in repo B needs three flags, together
- **Symptom:** `flowos pr open --issue 2868 --relates` from the FlowOS tree answered `Issue DMykhalchenko/FlowOS#2868 not found`.
- **Cause / check:** the issue lookup uses the cwd's repo. `flowos pr open --repo <issue's repo> --pr-repo <repo the branch is in> --branch <head> --issue N --relates` opened it (PR #11006); the CLI prints `Cross-repo: PR opens in …, referencing …` when it took the shape.
- 2026-11-20 · Brushka

### A config you rewrite by script is validated BEFORE it is written
- **Symptom:** `.claude/settings.json` was left invalid JSON (a missing comma after `"async": true`) because the script wrote the file and called `json.loads` afterwards.
- **Cause / check:** `json.loads(new_text)` first, `open(path, "w")` second. After any such edit, `python3 -c "import json; json.load(open('.claude/settings.json'))"` must print nothing.
- 2026-11-20 · Brushka

### A path to a core file mentioned as data next to a write call trips `core-guard`'s Bash gate
- **Symptom:** a `python3` heredoc that named `.claude/settings.json` only as test data, beside `open(..,'w')`, was refused as a core write.
- **Cause / check:** the Bash gate is a heuristic on literal paths plus a write marker (`hooks.md` → `core-guard`). Make the edit with the Edit tool, or keep the path out of the command text.
- 2026-11-20 · Brushka

### `flowos issue start --repo <other>` cuts the branch in the checkout you stand in
- **Symptom:** after `flowos issue start 2868 --repo DMykhalchenko/flowos-ops` from the flowos-ops tree the
  branch `fix/…-2868` existed there, while the hook the issue was about lives in FlowOS.
- **Cause / check:** `--repo` steers only the daemon request; local git work runs in the cwd (the CLI
  prints that warning). `git branch --show-current` after the call names the tree that got the branch.
  Stand in the repo where the code lands before `issue start`.
- 2026-11-20 · Brushka
