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
| Pre-implementation (any UI/frontend work) | `/frontend-ux` — rationale before code, canon check, mobile-first ergonomics, self-review checklist |
| Pre-implementation (UI with a Figma link) | `/figma-use` (before any `use_figma` call) — run after `/frontend-ux` when a Figma file is involved |
| Post-implementation, pre-PR | `/code-review`, `/verify` (if runtime behaviour changed) |
| Security-sensitive changes | `/security-review` |
| Cleanup / refactor | `/simplify` |
| PR inline review findings | `/code-review --comment` |
| App validation / UI screenshots | `/verify` — dev server startup, raw-CDP screenshot script (`cdpshot.js`), login credentials |

## MCP Servers

- **Workspace config:** the project-scoped MCP servers live in the committed root `.mcp.json` (currently the `github` HTTP server; its token comes from the `GH_TOKEN` environment variable — never hardcode it). Project plugin enablement and marketplaces live in `.claude/settings.json` (`enabledPlugins`, `extraKnownMarketplaces`), so a fresh clone inherits the same MCP servers and plugins. Personal-only entries stay in the gitignored `.claude/settings.local.json`.
- **GitHub MCP** (`mcp__github__*`) is available. Route GitHub work by operation type (see `AGENTS.md` → *GitHub access — route by operation type*): **reads** via `flowos` / `gh api` / `mcp__github__*` read tools; **creates** via `flowos` (branch/PR/issue lifecycle) — never raw `gh`/`mcp__github__*` write tools for process operations; **updates** via any source.
- **Figma** (`mcp__claude_ai_Figma__*`) is available for design-linked UI work: `get_design_context` / `get_screenshot` before implementing; `use_figma` to push layouts (invoke `/figma-use` first).
- **Telegram channel** (`reply`, `react`, `edit_message`) is active when the session is started with `--channels plugin:telegram@claude-plugins-official`; each session identifies by its own name in coordination messages. The `flowos-ops` daemon relays operational alerts (stuck agents, CI results, issue commands) to the shared chat — CLI sessions receive them via a mandatory persistent `flowos msg watch`. See `AGENTS.md` → *Telegram Channel* for the notification convention and startup protocol. Chat ID for all outbound notifications: `159142047`. Manage pairing/policy with `/telegram:access`.
- Other connectors (Gmail, Google Calendar, Drive, Notion) may appear but are not project-relevant.

## Session Memory and Bootstrap

- **Operating procedure (not optional)** — the tool-first workflow is the shared **FlowOS Operating Procedure**, synced copy at [`docs/process/flowos-operating-procedure.md`](docs/process/flowos-operating-procedure.md) (canonical in `flowos-ops`). Its mandatory session-start block + the flowos-first rule + the docs/ui canon-check hard gate are in `AGENTS.md` → *How to Start Any Task*. Use `flowos` (not raw `gh`/API) for issue/PR/planning ops; load a task with `flowos issue get <N> --context --diagrams --diff --related --pr-comments`.
- **Telegram startup (mandatory)** — receive the shared coordination chat from your first action, using **this session's own name** (never a hardcoded one): CLI sessions start a persistent `flowos msg watch` and announce with `flowos msg send "<session-name> ready — starting work"`; `--channels` sessions use the `reply` equivalent and process queued `<channel>` notifications. Not watching = silently missing peer dispatches and collision flags. See `AGENTS.md` → *Telegram Channel → Receiving coordination* for the full protocol.
- Start each implementation or PM session by reading `.tmp/flowos/context-index/flowos-context-guide.md`. See the `flowos-tooling` skill for the full table of daemon-maintained context files kept fresh by the `flowos-ops` daemon and when to read each one. The guide is regenerated host-local by `flowos context rebuild` (pre-commit hook) and by `flowos sync`; the daemon also maintains a *diagram index* (pointers to hand-authored mermaid/plantuml blocks — it indexes, it does not render).
- For PM/iteration context, also read `docs/reports/current-iteration.md` and `docs/reports/project-health.md` when present.
- **Multi-repo:** the daemon manages multiple repositories (per-repo `Repositories[]` config, composite issue key `(RepoOwner, RepoName, Number)`); `flowos issue start`/`finish`/`sync` accept `--repo owner/name`, defaulting to FlowOS. `flowos-ops` tooling issues are filed with `gh` (`flowos issue create` is FlowOS-only). See `AGENTS.md` → *Tooling, Build & Deploy* and the `flowos-tooling` skill → *Multi-repo*.
- **Memory scope (workspace vs personal):** durable, shareable project knowledge lives in committed files — `AGENTS.md`, `CLAUDE.md`, `.claude/skills/*`, and `docs/trace-map.md` — which are the version-controlled workspace source of truth. Claude Code auto-memory under `~/.claude/.../memory/` is inherently user- and machine-scoped and cannot be relocated into the repo; keep only personal, session-spanning context there (preferences, in-flight task state), never facts the team needs to share.

## Output Style

Concise, structured, repository-compliant, implementation-oriented. Do not invent requirements — raise open questions instead.
