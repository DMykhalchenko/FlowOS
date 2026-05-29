# Social Authentication Baseline

## Purpose

Define secure registration and authentication with external social providers.

## Supported Flows

- local account registration/login
- social registration/login (external identity provider)
- linking social identity to existing local account

## Candidate Providers

- Google
- Facebook
- Apple
- Telegram (as optional channel-specific auth)

## Account Linking Rules

- never auto-link by unverified email
- require explicit confirmation for linking when account already exists
- keep one internal user identity with multiple external login bindings
- store provider user id as immutable external key

## Tenant and Role Safety

- external login must resolve to tenant-aware account context
- role assignment is controlled by internal authorization rules, not by provider claims
- platform roles and studio roles remain separated

## Security Rules

- use OAuth2/OIDC flows through ASP.NET Core Identity + OpenIddict integration points
- validate issuer, audience, signature, and token lifetime
- protect against replay and CSRF for auth callbacks
- never store provider access tokens in plaintext

## GDPR Requirements

- process personal data lawfully, transparently, and for explicit purposes only
- collect only minimum required profile data from social providers
- provide consent tracking where required by law
- support data subject rights workflows (access, rectification, erasure, export)
- define retention limits and deletion/anonymization policy for auth-related personal data

## Fallback and Recovery

- keep local credential recovery path even for social-login users
- allow user to detach provider only when at least one safe login method remains
