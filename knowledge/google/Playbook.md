# Google Integrations Playbook (FlowOS)

## Practical scope
- Google Business Profile (discoverability)
- Analytics / Tag Manager (marketing measurement)

## Integration model
- Use provider credentials from externalized config.
- Keep APIs optional and failure-tolerant.
- Do not block core booking/payment flows on Google API availability.

## Security
- Service account / OAuth secrets never in code.
- Restrict key scopes to minimum required.

## SEO/Local actions
- Keep studio NAP consistency (name/address/phone).
- Sync core location metadata with website contact pages.
