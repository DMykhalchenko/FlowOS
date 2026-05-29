# Architecture Decision Records (ADR)

## Purpose

This folder captures significant architecture decisions for FlowOS in a durable, reviewable format.
ADRs explain why a decision was made, what alternatives were considered, and when the decision should be revisited.

## Numbering Convention

- Use zero-padded, sequential numbers: `0001`, `0002`, `0003`, ...
- File name format: `NNNN-short-kebab-case-title.md`
- Example: `0001-adopt-modular-monolith.md`
- Never renumber published ADRs.

## Status Values

- `Proposed`: Decision is drafted and awaiting acceptance.
- `Accepted`: Decision is approved and is the active baseline.
- `Superseded`: Decision is replaced by a newer ADR.
- `Deprecated`: Decision is no longer recommended and should not be used for new work.

## Required Sections

Each ADR must include:

1. Context
2. Decision
3. Considered Options
4. Consequences
5. Rollback / Revisit Criteria
6. Related Documents
