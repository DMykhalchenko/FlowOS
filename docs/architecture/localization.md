# Localization

Trace ID: TRC-LOCALIZATION-001

## Supported Languages

- Ukrainian (`uk-UA`) default
- English (`en`) supported
- Russian (`ru`) optional

## Strategy

- Domain returns error codes only.
- Localization is applied in API/UI/notification layers.
- Templates are keyed by stable identifiers.

## Localization Areas

- Error localization
- Notification localization
- UI localization

## Fallback Behavior

1. Tenant preferred language
2. User preferred language
3. System default `uk-UA`
4. Fallback `en` if key missing

## Tenant Language Settings

- Default tenant language
- Allowed language set per tenant
- Optional per-channel language overrides

## Rules

- No localized text in domain layer.
- Missing localization keys must be detectable in CI.

## Examples

- `booking.class_is_full` -> `uk-UA`: localized phrase
- Same code -> `en`: translated phrase
