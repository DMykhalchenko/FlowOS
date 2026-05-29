# n8n Playbook (FlowOS)

## Role
External orchestration and low-code automation.

## Good use cases
- Lead routing
- Marketing sequences
- Admin alerts
- Cross-system glue logic

## Boundaries
- Do not place core booking/payment/business invariants only in n8n.
- Keep source-of-truth in FlowOS modules.

## Reliability
- Version workflows.
- Protect credentials.
- Monitor failed executions.
- Keep idempotency where workflows trigger callbacks into FlowOS.
