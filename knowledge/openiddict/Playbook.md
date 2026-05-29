# OpenIddict Playbook (FlowOS)

## Required auth capabilities
- Local registration/login
- Social login/registration
- Token + refresh token API model

## Security rules
- Validate issuer/audience/signature/lifetime.
- Store client secrets securely.
- Use PKCE for public clients.

## Identity model
- Keep platform roles and studio roles separate.
- External identities mapped to tenant-aware user accounts.
- No auto-linking by unverified email.

## GDPR alignment
- Data minimization for social profile claims.
- Support deletion/export workflows.
