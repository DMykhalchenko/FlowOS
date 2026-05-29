# LiqPay Playbook (FlowOS)

## Payment flow
1. Create checkout payload on server.
2. Persist pending payment record.
3. Redirect client to provider/payment form.
4. Receive callback/webhook.
5. Validate signature.
6. Reconcile status via API when needed.
7. Emit payment status event.

## Security essentials
- Private key only server-side.
- Signature validation mandatory before state change.
- Idempotency for duplicate callbacks.
- Full audit trail for transitions.

## Domain separation
- Keep separate models:
  - client -> studio payments
  - studio -> platform billing
  - internal credits/wallet (separate from external money)

## Failure handling
- Mark failed/canceled states explicitly.
- Retry reconciliation on transient provider/network errors.
