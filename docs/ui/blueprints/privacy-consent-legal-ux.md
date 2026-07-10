# Privacy, Consent, and Legal UX

Trace IDs: TRC-PRIVACY-CONSENT-001
Related: #336

## Purpose

Define the user-facing privacy, consent, and legal experience for FlowOS — cookie and marketing consent, terms acceptance, legal access points, external-integration consent, and data export/deletion requests. Policy and compliance rules are authoritative in `docs/architecture/privacy-and-compliance.md` and `docs/architecture/data-retention.md`; this document specifies the **UX** that satisfies them. It does not implement components.

## Contract Boundary

- Consent decisions are recorded server-side and auditable; the UI never treats a client-side toggle as the source of truth.
- Legal copy (terms, privacy policy) is content owned by the tenant/platform, not hard-coded in components.
- Withdrawing consent is always as easy as granting it (GDPR; see privacy-and-compliance.md).
- External-integration consent follows data minimization — request only the scopes the feature needs (mirrors the social-provider scope config in `AddSocialProviders`).

## Consent Model (UX overview)

| Consent | Scope | Where captured | Withdrawable at |
|---|---|---|---|
| Essential cookies | Device | Implicit (no banner gate for strictly-necessary) | — |
| Analytics/marketing cookies | Device | Cookie banner | Cookie settings link (footer) |
| Marketing communications | User | Registration (opt-in, unchecked) + preference center | Notification preferences (see `docs/ui/contracts/data-access-patterns.md` and feature #334) |
| Terms of Service + Privacy Policy | User | Registration gate | Re-prompt on version change |
| Telegram account linking | User | Linking flow | Account → connected accounts |
| Google integration | Tenant/User | Integration connect flow | Integration settings (revoke) |
| Meta integration | Tenant/User | Integration connect flow | Integration settings (revoke) |

## Cookie Consent UX

- A non-blocking banner on first visit: accept all / reject non-essential / manage categories. Strictly-necessary cookies are never gated.
- Categories (essential, analytics, marketing) each toggle independently; the choice persists and is re-editable via a persistent "Cookie settings" footer link.
- The banner does not trap focus or block the page; it is dismissible by keyboard and respects reduced motion.

## Marketing Consent UX

- Opt-in only: the marketing checkbox at registration is unchecked by default.
- A preference center (under account settings / notification preferences, feature #334) lets the user toggle channels (email, Telegram) independently; each change is recorded with a timestamp.
- Every marketing message carries an unsubscribe path that lands on the preference center.

## Terms & Privacy Acceptance

- Registration requires explicit acceptance of Terms + Privacy Policy before the account is created (a checkbox with links that open the documents; not pre-checked).
- On a material version change, the user is re-prompted at next sign-in and must accept to continue; the accepted version + timestamp are recorded.
- See `docs/ui/contracts/authentication-authorization.md` for the surrounding auth flow.

## Legal Access Points

- Public footer and the account area link to the current Terms and Privacy Policy.
- Each document shows its effective date and version.

## External Integration Consent

- Connecting Telegram, Google, or Meta shows an explicit consent step naming exactly what data is accessed and why, before the provider redirect — data minimization per privacy-and-compliance.md.
- Connected integrations are listed in settings with a one-tap **revoke**; revoking stops future access and triggers provider token disposal.
- Tenant-scoped integrations make clear that the connection is owned by the studio, not the individual.

## Data Export & Deletion Request UX

Two distinct GDPR flows exist, opposite in direction — do not conflate them:

**(a) Host-initiated CRM client erasure (tenant-scoped, existing).** A studio host erases one of their own CRM `Client` records via `Client.Erase()`/`EraseClientDataCommand`, exposed as `POST /admin/gdpr/erase/{clientId}` with status via `/admin/gdpr/erasure-status/{clientId}`. This affects one tenant's copy of that person's data — a host managing their own studio's records, not the person themself acting on their own account.

**(b) Self-service account privacy request (platform-scoped, #2144).** A signed-in user requests **export** or **deletion** of their own account from the Приватність settings tab (`/me/settings`, `/practitioner/settings`, `/admin/settings` — same body, `PrivacySettingsBody`). Requests are confirmed inline (irreversible-action confirmation, per component-canon §4a's validation-surface convention) and tracked via `PrivacyRequest` (`RequestDataExportCommand`/`RequestAccountDeletionCommand`/`GetMyPrivacyRequestsQuery`). This is platform-scoped, not tenant-scoped — a "delete my account" request affects the person's single platform identity across every tenant they touch, not one studio's records. Fulfillment (compiling the export, actually anonymizing data across every module) is manual/ops-side in this pass — the request is only recorded, not automatically executed; an automated cross-module fulfillment pipeline is deferred future work.

## Consent Audit Requirements

- Every consent grant/withdrawal records: subject, consent type, value, version of the legal/policy text, channel, and timestamp — an append-only audit trail (aligns with Compliance Controls in privacy-and-compliance.md).
- The audit record, not the UI state, is authoritative for "did the user consent".
- Admin/privacy surfaces can view a user's current consent state and its history.

## Tenant-Level Privacy Settings

- A studio configures tenant-scoped privacy options (e.g. which integrations are offered, marketing defaults within legal limits, retention choices bounded by `data-retention.md`).
- Tenant settings never weaken a user's individual consent rights.

## Accessibility & Microcopy

- Consent controls have clear labels and never rely on colour alone; the banner and dialogs are keyboard-operable and announced to assistive tech.
- Copy is plain-language, localized, and free of dark patterns (no pre-checked consents, no asymmetric accept/reject prominence). See `docs/ui/design-policy.md` (message standards) and `docs/ui/contracts/frontend-architecture-and-client-experience.md` (interaction/motion/a11y).

## Follow-Up Implementation Tasks

- Build the cookie consent banner + category store and the "Cookie settings" entry point.
- Add the Terms/Privacy acceptance gate (registration + version re-prompt) and persist accepted version.
- Build the consent audit record and the user/admin consent-history views.
- Add the integration consent step + revoke to the connect flows (Telegram/Google/Meta).
- Build the self-service export request + status UX over the GDPR backend; add the export fulfilment endpoint.
- Add tenant-level privacy settings.

## References

- `docs/architecture/privacy-and-compliance.md`
- `docs/architecture/data-retention.md`
- `docs/ui/contracts/authentication-authorization.md`
- `docs/ui/component-catalog.md`
- `docs/ui/contracts/data-access-patterns.md`
- `docs/ui/design-policy.md`
- `docs/ui/contracts/frontend-architecture-and-client-experience.md`
