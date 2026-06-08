# FlowOS — Claude Code Instructions

The canonical rules for every agent live in `AGENTS.md`, imported below. This file adds only the Claude-Code-specific layer: subagents, skills, MCP, and session memory. When anything conflicts, `AGENTS.md` wins.

@AGENTS.md

---

## Subagents

Specialized FlowOS subagents live in `.claude/agents/`. Delegate to them for substantive, well-scoped work (not one-off lookups). See the table in `AGENTS.md` → Subagents. Quick map:

- Architecture review → `flowos-architecture-reviewer`
- Domain design → `flowos-domain-designer`
- Issue planning / decomposition → `flowos-issue-planner`
- Test strategy / coverage review → `flowos-testing-reviewer`
- PR authoring → `flowos-pr-author`
- PR review → `flowos-pr-reviewer`

## Skills — Lifecycle Mapping

Skills are invoked with `/skill-name`. Reserve them for substantive lifecycle gates, not lookups.

| Stage | Skills |
|-------|--------|
| Pre-implementation (UI with a Figma link) | `/figma-use` (before any `use_figma` call) |
| Post-implementation, pre-PR | `/code-review`, `/verify` (if runtime behaviour changed) |
| Security-sensitive changes | `/security-review` |
| Cleanup / refactor | `/simplify` |
| PR inline review findings | `/code-review --comment` |
| App validation | `/run`, `/verify` |

## MCP Servers

- **No GitHub MCP** is connected. Use `flowos-github` (structured/audited) or the `gh` CLI (quick reads) for all GitHub work — never `mcp__github__*`.
- **Figma** (`mcp__claude_ai_Figma__*`) is available for design-linked UI work: `get_design_context` / `get_screenshot` before implementing; `use_figma` to push layouts (invoke `/figma-use` first).
- Other connectors (Gmail, Google Calendar, Drive, Notion) may appear but are not project-relevant.

## Session Memory and Bootstrap

- Start each implementation or PM session by reading `.tmp/flowos/context-index/flowos-context-guide.md` (see `AGENTS.md` → How to Start Any Task).
- For PM/iteration context, also read `docs/reports/current-iteration.md` and `docs/reports/project-health.md` when present.

## Output Style

Concise, structured, repository-compliant, implementation-oriented. Do not invent requirements — raise open questions instead.
