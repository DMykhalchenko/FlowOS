# LiqPay for FlowOS

## Role
Primary provider for client->studio payments.

## Mandatory flow
1. Create checkout request.
2. Persist pending payment state.
3. Receive callback/webhook.
4. Validate callback signature.
5. Reconcile final status via status API if needed.
6. Publish payment status events.

## Security rules
- Never trust raw callback without signature validation.
- Keep private key only on server side.
- Separate external payment states from internal credits/wallet states.

## Official docs
- API root: https://www.liqpay.ua/doc/api
- Checkout: https://www.liqpay.ua/doc/api/internet_acquiring/checkout
- Callback/signature: https://www.liqpay.ua/doc/api/callback
- Payment status: https://www.liqpay.ua/doc/api/information/status_payment
