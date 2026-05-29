# n8n Reference (Offline Snapshot for FlowOS)

## Scope in FlowOS
- External automation/orchestration layer
- Marketing/ops workflows and integration glue
- Not a replacement for core domain logic

## Recommended architecture pattern
- FlowOS emits events / exposes APIs
- n8n consumes events or polls where needed
- n8n calls FlowOS APIs for non-critical orchestration

## Security baseline
- credentials stored in n8n credentials store, not plain text
- secure ingress (auth, IP/network controls)
- avoid publicly exposed admin/editor endpoints
- separate environments (dev/stage/prod)

## Reliability baseline
- workflow versioning and review before publish
- retry strategy for transient external failures
- idempotency keys when calling FlowOS mutation endpoints
- execution failure alerting and periodic review

## Good use cases
- lead routing
- reminder escalation to external channels
- campaign automation
- admin alerts and reporting workflows

## Anti-patterns
- implementing payment source-of-truth logic in n8n
- critical booking consistency relying only on n8n execution
- unbounded retries without idempotency protection

## Operational checklist
- document each production workflow owner
- define rollback/disable procedure
- keep backup/export plan for workflows

## Key references
- Docs root: https://docs.n8n.io/
- API: https://docs.n8n.io/api/
- Hosting: https://docs.n8n.io/hosting/
- Security: https://docs.n8n.io/hosting/securing/
