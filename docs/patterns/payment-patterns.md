# Payment Patterns

Trace ID: TRC-PATTERN-PAYMENT-001

## Purpose

Define payment workflow boundaries for FlowOS with LiqPay as primary provider.

## Domain Separation Rules

- separate client-to-studio payments from studio-to-platform billing
- do not share state models between these two payment domains
- keep payment orchestration in Payments module, not in UI components
- keep internal credits/wallet accounting separate from external money/payment provider states

## Workflow Pattern

Standard payment flow:

1. create checkout request
2. store pending payment intent/state
3. redirect client to provider flow
4. validate callback/webhook signature and payload
5. reconcile final status asynchronously
6. publish payment status events for downstream modules

## State Pattern

Recommended status states:

- Pending
- Authorized (optional)
- Succeeded
- Failed
- Canceled
- Refunded (when applicable)

State transitions must be auditable and idempotent.

Internal credit transactions must also be auditable and idempotent.

## Security Pattern

- verify LiqPay callback authenticity before state changes
- never trust raw callback status without validation
- do not log sensitive secrets or card data

## Testing Pattern

Add integration tests for:

- valid callback signature path
- invalid callback signature rejection
- duplicate callback idempotency
- reconciliation update path
