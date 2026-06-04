# FlowOS GitHub Automation

All GitHub process and backlog automation runs through the `flowos-github` CLI tool (`tools/FlowOS.Tools.GitHub`).

This directory contains configuration files only — no scripts.

## Configuration ownership model

| File | Lifecycle | Owner |
|------|-----------|-------|
| `flowos-github.config.json` | Active — CLI defaults | Repo config (override via env vars) |
| `backlog-map.flowos.json` | Bootstrap seed only | GitHub native relations (canonical after initial seeding) |
| `label-taxonomy.flowos.json` | Compatibility override | Tool-embedded in `FlowOS.Tools.GitHub` (file is optional override) |
| `milestones.flowos.json` | Compatibility override | Tool-embedded in `FlowOS.Tools.GitHub` (file is optional override) |
| `project-fields.flowos.json` | Compatibility override | Tool-embedded in `FlowOS.Tools.GitHub` (file is optional override) |

**The tool-embedded defaults in `tools/FlowOS.Tools.GitHub/Defaults/` are the canonical source for label taxonomy, milestones, and project field schema.** The JSON files in this directory are optional overrides — they are loaded only when present and will not cause errors when absent.

## `flowos-github.config.json`

Supplies CLI global defaults. The following values can also be set via environment variables, which take precedence over the file:

| Config field | Environment variable |
|---|---|
| `repository.owner` | `FLOWOS_REPO_OWNER` |
| `repository.name` | `FLOWOS_REPO_NAME` |
| `project.title` | `FLOWOS_PROJECT_TITLE` |
| `project.nodeId` | `FLOWOS_PROJECT_NODE_ID` |

## `backlog-map.flowos.json`

**Bootstrap seed only.** Used once to establish GitHub native sub-issue relations. After the initial seeding pass, GitHub Relations/Sub-issues are canonical — this file should not be updated to reflect ongoing changes. When the backlog relation seed is complete, this file may be archived or removed.

## CLI quick reference

```sh
# Build locally
dotnet publish tools/FlowOS.Tools.GitHub/FlowOS.Tools.GitHub.csproj -c Release --output .flowos-tooling/bin

# Validate a PR body
./.flowos-tooling/bin/flowos-github pr validate --pr <N>

# Open a PR pre-populated from issue context
./.flowos-tooling/bin/flowos-github pr open --issue <N>

# Start a dev branch for an issue
./.flowos-tooling/bin/flowos-github dev start --issue <N>

# Sync issue metadata
./.flowos-tooling/bin/flowos-github issue sync --issue <N>

# Bulk backlog metadata sync — preview
./.flowos-tooling/bin/flowos-github backlog sync --dry-run

# Detect backlog drift
./.flowos-tooling/bin/flowos-github drift detect

# All commands
./.flowos-tooling/bin/flowos-github --help
```

Full CLI reference: `docs/process/project-management/github-management-automation.md`

PR creation and automation conventions: `docs/process/project-management/github-pr-automation.md`

## Extension model

To add a new process check or automation:
1. Implement the logic in `tools/FlowOS.Tools.GitHub` (new operation or extend existing).
2. Classify each finding as `SafeToApply`, `RequiresConfirm`, or `ManualOnly` via `ProcessPipeline`.
3. Add a CLI command in `Cli/Commands/` and register in `Program.cs`.
4. Wire the command in the relevant GitHub Actions workflow step.
5. Do not add inline validation logic to workflow YAML.

To update the canonical label taxonomy, milestone roadmap, or project field schema, edit the corresponding `Defaults/*.cs` file in `tools/FlowOS.Tools.GitHub/Defaults/` and rebuild the tool.
