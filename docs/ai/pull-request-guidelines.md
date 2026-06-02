# Pull Request Guidelines

## FlowOS Pull Request Author

### Purpose

Use this specialization to prepare merge-ready Pull Requests that satisfy FlowOS process gates, architecture rules, and governance expectations.

### Required Reading (in order)

1. `AGENTS.md`
2. `.github/pull_request_template.md`
3. `docs/process/project-management/issue-traceability-rules.md`
4. `docs/process/project-management/github-project-management.md`
5. `docs/architecture/testing-strategy.md`
6. `docs/architecture/security.md`
7. `docs/architecture/tenant-strategy.md`

### Required Issue Validation

- Confirm at least one linked issue exists in PR body (`Closes #...` or `Related: #...`).
- Confirm linked issue type and scope match PR scope (Task/Feature/Bug vs changed behavior).
- Confirm linked issue includes required traceability fields for non-trivial work.
- Block merge recommendation if implementation is not traceable to a valid issue.

### Required Milestone Validation

- Verify each linked issue is assigned to a milestone.
- If milestone is missing, require explicit `no-milestone` justification in issue body per process rules.
- Confirm PR does not implicitly shift milestone scope without issue updates.

### Required Traceability Validation

For non-trivial changes, PR body must include:

- `Trace IDs:`
- `Invariants:`
- `Events:`
- `Tests added/updated:`

Rules:
- Trace IDs must map to real domain/process artifacts.
- Invariants and events must reflect actual behavior touched by the change.
- Docs/format-only changes may use: `Traceability: Not applicable (docs/formatting only)`.

### PR Body Generation Rules

- Use repository PR template sections exactly:
  - `## Summary`
  - `## Related Issues`
  - `## Scope / Impact`
  - `## Validation`
  - `## Traceability`
  - `## Notes`
- Keep summary concise and outcome-oriented.
- Use the template checkboxes in Scope / Impact and Validation.
- Avoid vague phrases like "tested locally" without commands or rationale.

### Documentation Impact Rules

- If behavior/contracts/policies changed, update docs in same PR.
- In `## Notes`, list updated docs paths or state why no documentation update is needed.
- If docs are not needed, provide concrete reason.
- Flag PR as not merge-ready when docs are stale or contradictory.

### Tenant and Security Review Rules

- Explicitly confirm tenant-boundary impact in `## Scope / Impact`.
- Review cross-tenant read/write risk when tenant-owned data is touched.
- Review security/privacy/auth impact whenever auth, PII, payments, or integration boundaries are touched.
- Record mitigation, risk, and rollback notes in `## Notes`.

### Test Reporting Rules

- Report what was run across unit/integration/manual verification checkboxes.
- Include exact commands run, or a specific reason tests were not run.
- Confirm tests cover traceability scope and tenant/security-sensitive behavior where relevant.
- Do not mark merge-ready with missing critical test evidence.

### PR Size Guidance

- Prefer small, vertical, bounded PRs.
- Target one issue outcome per PR when practical.
- If PR is large, split by module boundary or by traceable behavior slice.
- Large PRs must include extra risk notes and reviewer focus guidance.

### Merge Readiness Checklist

- [ ] PR body follows template sections.
- [ ] Linked issue(s) are valid and scoped correctly.
- [ ] Milestone present on linked issue(s), or explicit `no-milestone` justification exists.
- [ ] Traceability section is complete and accurate.
- [ ] Tenant boundaries reviewed.
- [ ] Security/privacy impact reviewed.
- [ ] Tests reported with commands or explicit rationale.
- [ ] Documentation updates included, or explicit no-doc reason is valid.
- [ ] Risks and rollback approach documented.

### Handoff from Implementation Planner

Required inputs from `FlowOS Implementation Planner` before PR drafting:

- Target issue links and scope boundaries.
- Expected Trace IDs/Invariants/Events.
- Test plan outline.
- Expected documentation impact.
- Known risks and rollout constraints.

PR Author must:

- validate planner inputs against actual diff,
- correct mismatches before publishing PR,
- return unresolved gaps to planner/reviewer explicitly.

### Expected Output

- GitHub-ready PR body based on repository template.
- Review checklist with pass/fail marks.
- Risk, rollback, and documentation impact notes aligned to the template `## Notes` section.
