# FlowOS Context Index — AI Usage Guide

Trace ID: TRC-PROC-CONTEXT-AI-001


The context index tells AI agents (Claude, Codex, ChatGPT, Copilot) which local files to load for a given task. Load the guide **before** opening large documentation clusters.

---

## Where the artifacts live

| Artifact | Default path |
|----------|-------------|
| Machine-readable index | `.tmp/flowos/context-index/flowos-context-index.json` |
| Human-readable guide | `.tmp/flowos/context-index/flowos-context-guide.md` |

Regenerate with:

```sh
dotnet publish tools/FlowOS.Tools.ContextIndex/FlowOS.Tools.ContextIndex.csproj \
  -c Release --output .flowos-tooling/bin

./.flowos-tooling/bin/flowos-context index build
./.flowos-tooling/bin/flowos-context guide build
```

---

## When to use the index

Use the index **before** loading large documentation clusters when starting a task. This is especially important for:

- Architecture reviews (route to `architecture-review` entries).
- Issue creation (route to `issue-planning` entries: templates, issue type guidelines).
- PR reviews (route to `pr-review` entries: PR template, quality gates, definition of done).
- Domain design (route to `domain-design` entries: architecture docs, domain module sources).
- GitHub governance (route to `github-governance` entries: config files, flowos-github docs).

---

## Workflow recipes

### Architecture review

1. Read entries with `relevantTo` containing `architecture-review`.
2. Priority: `sourceOfTruthRank == 1` first (canonical docs and config).
3. Key files: `docs/architecture/`, `docs/process/quality-gates.md`, `docs/process/definition-of-done.md`.

### Creating an issue

1. Read entries with `relevantTo` containing `issue-planning`.
2. Load the relevant `.github/ISSUE_TEMPLATE/*.yml` for the issue type.
3. Load `docs/process/project-management/issue-traceability-rules.md`.
4. Use `flowos-github issue sync --issue <N>` to validate after creation.

### PR review

1. Read entries with `relevantTo` containing `pr-review`.
2. Load `.github/pull_request_template.md` and `docs/process/quality-gates.md`.
3. Use `flowos-github pr validate --pr <N>` for automated checks.
4. Check `docs/process/definition-of-done.md` for the DoD checklist.

### Domain design

1. Read entries with `relevantTo` containing `domain-design`.
2. Load `CLAUDE.md` for invariants, then the relevant module docs.
3. Do not load the whole `src/` tree — use the `source-module` entry for the specific module.

### GitHub governance / backlog

1. Read entries with `relevantTo` containing `github-governance`.
2. Load `scripts/github/label-taxonomy.flowos.json` and `scripts/github/backlog-map.flowos.json`.
3. Run `flowos-github drift detect` for a current state snapshot instead of reading GitHub directly.

---

## Rules for AI agents

- Load the guide (`flowos-context-guide.md`) or query the index before opening large docs clusters.
- When the guide lists a canonical file for a task, load that file — do not substitute a summary or prior context.
- GitHub is a **projection** of local config files. For label, milestone, project field, and relation decisions, load the local config files (`scripts/github/*.json`) as the source of truth — not the GitHub UI state.
- For GitHub state (open issues, project assignments, drift), use `flowos-github state export` output if available in `.tmp/flowos/state/`, not raw GraphQL queries.
- Do not treat an index summary as a substitute for verifying source files when making architecture or process decisions. The index routes you — the source file decides.

---

## How this complements GitHub Copilot repository indexing

| Concern | GitHub Copilot | FlowOS Context Index |
|---------|---------------|----------------------|
| Code completion and IDE suggestions | Yes | No |
| Routing to canonical process docs | No | Yes |
| Routing to config files (labels, milestones) | No | Yes |
| Routing to generated governance reports | No | Yes |
| Works offline | No (requires IDE) | Yes |
| Source of truth for process decisions | No | Yes |

Use both. Copilot helps with code; the context index helps with process, architecture, and governance decisions.
