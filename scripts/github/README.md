# FlowOS GitHub Automation

All GitHub process and backlog automation runs through the `flowos-github` CLI tool (`tools/FlowOS.Tools.GitHub`).

This directory contains **configuration files only** — no scripts.

## Config files

| File | Purpose |
|------|---------|
| `flowos-github.config.json` | CLI global defaults (owner, repo, project title) |
| `label-taxonomy.flowos.json` | Canonical label definitions (name, color, description) |
| `milestones.flowos.json` | M0–M4 milestone roadmap |
| `project-fields.flowos.json` | FlowOS Roadmap project field definitions and valid options |
| `backlog-map.flowos.json` | Canonical parent/child issue hierarchy |

## CLI quick reference

```sh
# Build locally
dotnet publish tools/FlowOS.Tools.GitHub/FlowOS.Tools.GitHub.csproj -c Release --output .flowos-tooling/bin

# Validate a PR body
./.flowos-tooling/bin/flowos-github pr validate --pr <N> --owner <o> --repo <r>

# Open a PR pre-populated from issue context
./.flowos-tooling/bin/flowos-github pr open --issue <N> --owner <o> --repo <r>

# Start a dev branch for an issue
./.flowos-tooling/bin/flowos-github dev start --issue <N> --owner <o> --repo <r>

# Sync issue metadata (label → project fields, empty project Status → board column, status:needs-info)
./.flowos-tooling/bin/flowos-github issue sync --issue <N> --owner <o> --repo <r>

# Bulk backlog metadata sync — preview (dry-run)
./.flowos-tooling/bin/flowos-github backlog sync --dry-run

# Bulk backlog metadata sync — apply (daily metadata-sync.yml schedule includes closed issues)
./.flowos-tooling/bin/flowos-github backlog sync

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
