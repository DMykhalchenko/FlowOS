# Cloudflare Reference (Offline Snapshot for FlowOS)

## Scope in FlowOS
- DNS, TLS termination, CDN for static assets
- WAF/rate limiting/bot protection for public endpoints
- Optional: Tunnel, Turnstile, R2

## Baseline security profile
- SSL/TLS mode: Full (strict)
- WAF managed rules: enabled
- Rate limiting for sensitive endpoints:
  - `/api/auth/*`
  - `/api/booking/*`
  - `/api/payments/webhook/*`

## Cache policy baseline
- Cache static assets aggressively (versioned files)
- Bypass cache for dynamic API/booking/payment routes
- Never cache webhook callbacks

## Zero-trust/Tunnel readiness
- Keep origin service not directly exposed where possible
- Plan for private ingress via Cloudflare Tunnel
- Restrict admin access by identity/network policies

## Observability/ops notes
- preserve original visitor IP in logs for audit/security
- monitor WAF/rate-limit events for false positives
- test security rules against real booking/payment user journeys

## Pitfalls
- over-aggressive bot/rate rules can break checkout
- accidental caching of dynamic endpoints causes stale data issues
- exposing detailed diagnostics publicly increases attack surface

## Key references
- Developer docs root: https://developers.cloudflare.com/
- Fundamentals: https://developers.cloudflare.com/fundamentals/
- WAF: https://developers.cloudflare.com/waf/
- Rate limiting: https://developers.cloudflare.com/waf/rate-limiting-rules/
- Tunnel: https://developers.cloudflare.com/cloudflare-one/connections/connect-networks/
