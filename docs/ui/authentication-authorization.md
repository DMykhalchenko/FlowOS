# Authentication and Authorization UX

Trace IDs: TRC-UI-BLUEPRINT-001
Related: #320

## Purpose

Define Web UI behavior for authentication, current user identity, route protection, permission visibility, and tenant context.

## Session UX

| Scenario | UI behavior |
|---|---|
| Anonymous user opens protected route | Redirect to sign-in with return URL. |
| Successful sign-in | Restore return URL when safe; otherwise route to role default entry point. |
| Expired session | Show expired-session message and return to sign-in. |
| Sign out | Clear tenant-scoped client cache and return to public or sign-in route. |
| Multiple tenant memberships | Route to tenant selection before tenant-owned UI. |

## Current User Display

The app shell user menu shows:
- display name or email
- active role context where useful
- profile
- security settings
- linked accounts
- sign out

Do not expose raw claims, token values, tenant IDs, or internal permission names in normal UI.

## Route Protection

| Status | UI response |
|---|---|
| `401 Unauthorized` | Sign-in prompt with return URL. |
| `403 Forbidden` | Access denied page with safe explanation. |
| Missing tenant context | Tenant selection or tenant unavailable page. |
| Suspended tenant | Tenant unavailable page; privileged support links only where allowed. |
| Missing permission for action | Hide or disable action with optional explanation. |

## Permission Visibility

- Navigation visibility is based on server-provided authorization state.
- Direct route access still calls protected APIs and must fail server-side if unauthorized.
- Hidden actions are not security.
- Disabled privileged actions should explain what permission or tenant state is missing in user-friendly language.

## Tenant Context

- Active tenant is visible in tenant-owned shells.
- Tenant switcher appears only for multi-tenant users.
- Tenant switch clears tenant-scoped cache and background data.
- Client-owned pages also enforce ownership scope.
- Platform routes require global scope and platform role.

## Telegram Account Linking

Telegram entry links must:
- resolve tenant context first
- validate Telegram identity binding
- route unlinked users to `/account/telegram-link`
- avoid displaying tenant-owned data before auth and binding complete

## Follow-Up Implementation Tasks

- Build sign-in/sign-out pages.
- Build current user endpoint consumption.
- Build route guards for auth, tenant, global, ownership, and permission checks.
- Build forbidden and tenant unavailable pages.
- Build tenant selection and tenant switch behavior.
