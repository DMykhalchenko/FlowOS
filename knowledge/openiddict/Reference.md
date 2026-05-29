# OpenIddict Reference (Offline Snapshot for FlowOS)

## Scope in FlowOS
- OAuth2/OIDC support for API-first architecture.
- Works with ASP.NET Core Identity.
- Supports local auth + social provider federation.

## Required capability set
- local registration/login
- social login and account linking
- token + refresh token flows
- role-aware authorization boundaries (platform vs studio)

## Security checklist
- enforce issuer/audience/token lifetime validation
- protect signing/encryption credentials
- PKCE for public/native clients
- strict redirect URI validation
- disable unsafe/grant types not needed by product

## Multi-tenant/auth model notes
- external identity maps to tenant-aware internal user
- no auto-linking by unverified email
- role assignment controlled internally, not trusted directly from external claims

## Operational checklist
- key rotation strategy documented
- token revocation/logout behavior defined
- audit auth-related state changes

## GDPR alignment
- data minimization for external profile claims
- support delete/export workflows
- retention policy for auth artifacts

## Key references
- Root: https://documentation.openiddict.com/
- Introduction: https://documentation.openiddict.com/introduction
- Configuration: https://documentation.openiddict.com/configuration/index.html
