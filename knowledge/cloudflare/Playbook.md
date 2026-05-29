# Cloudflare Playbook (FlowOS)

## What we use
- DNS + TLS
- CDN caching for static/public assets
- WAF + rate limiting for auth/booking/payment endpoints
- Optional: Tunnel, Turnstile, R2

## Baseline setup
1. Put zone behind Cloudflare proxy.
2. Set SSL mode: Full (strict).
3. Enable WAF managed rules.
4. Add rate-limits for `/api/auth/*`, `/api/booking/*`, `/api/payments/webhook/*`.
5. Cache static assets only; bypass dynamic API and payment callbacks.

## Recommended rules
- Block countries only if business-approved.
- Bot management challenge for suspicious traffic.
- Strict rule for admin URLs by IP/identity if possible.

## Tunnel-ready architecture
- Keep origin private; avoid hard dependency on public inbound ports.
- Route through Cloudflare Tunnel when deployed in private network.

## Gotchas
- Never cache webhook endpoints.
- Verify real client IP forwarding when logging/auditing.
- Test WAF rules against legitimate booking flow before production rollout.
