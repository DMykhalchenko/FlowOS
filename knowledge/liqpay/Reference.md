# LiqPay Reference (Offline Snapshot for FlowOS)

## Scope in FlowOS
- Client -> Studio payments.
- Not used for internal credits accounting.

## Core API flow (implementation outline)
1. Server builds request payload (`data`) with operation parameters.
2. Server signs payload (`signature`) using private key.
3. Frontend submits signed form/redirect for checkout.
4. LiqPay callback/webhook returns `data` + `signature`.
5. Server verifies callback signature before any state mutation.
6. Server updates payment state idempotently.
7. Optional reconciliation by status API for uncertain states.

## Minimal state model recommendation
- Pending
- Succeeded
- Failed
- Canceled
- Refunded

## Callback verification checklist
- Verify signature with server-side secret.
- Validate merchant/public key context.
- Validate order/payment identifiers.
- Handle duplicate callback delivery safely.
- Record full audit trail (before/after state).

## Security notes
- Never expose private key to client.
- Do not log secrets or raw sensitive payload fields.
- Separate webhook endpoint from public pages and protect with rate limiting/WAF.

## Testing checklist
- valid signature callback accepted
- invalid signature callback rejected
- duplicate callback is idempotent
- transient reconciliation failure retries

## Key references
- API root: https://www.liqpay.ua/doc/api
- Checkout: https://www.liqpay.ua/doc/api/internet_acquiring/checkout
- Callback: https://www.liqpay.ua/doc/api/callback
- Status: https://www.liqpay.ua/doc/api/information/status_payment
