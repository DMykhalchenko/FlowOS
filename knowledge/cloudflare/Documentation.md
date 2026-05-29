# Cloudflare for FlowOS

## Use in FlowOS
- DNS, SSL/TLS, CDN, WAF, DDoS/rate limiting, bot protection.
- Optionally: Tunnel, Turnstile, R2, Workers.

## Implementation notes
- Keep origin private when possible (Tunnel-ready architecture).
- Protect admin/auth/webhook endpoints with stricter rules.
- Keep caching rules explicit for dynamic booking/payment paths.

## Official docs
- https://developers.cloudflare.com/
- https://developers.cloudflare.com/fundamentals/
- https://developers.cloudflare.com/cloudflare-one/connections/connect-networks/
