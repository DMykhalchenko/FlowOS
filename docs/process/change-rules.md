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

## Ukrainian twins of the key documents

`README.md`, `CONTRIBUTING.md`, `CODE_OF_CONDUCT.md`, `SECURITY.md`, `DCO.md` and `docs/README.md` each have a
Ukrainian twin (`*.uk.md`, #12546). **A change to one changes its twin in the same PR**, or the PR body says why
not. The English text governs; the DCO certificate and `LICENSE` exist in English only. `KeyDocumentTwinGuardTests`
holds the mechanical half — both files exist, link each other in their opening lines and have the same `##`
sections; whether the prose agrees is the author's and the reviewer's.
