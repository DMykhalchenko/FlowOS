# Change Rules

Trace ID: TRC-PROC-CHANGE-RULES-001

## Before Changes

1. Inspect existing structure.
2. Identify module ownership.
3. Avoid cross-module coupling.
4. Prefer minimal vertical changes.
5. Add or update tests when behavior changes.
6. Update documentation when architecture changes.

## Prohibited Without Explicit Approval

- large rewrites
- silent architecture direction changes
- dependency additions without rationale
- replacing chosen technologies

## Automation Preference

- prefer PowerShell for project scripts and automation tasks unless a justified exception exists
