# Error Handling and Localization Patterns

Trace ID: TRC-PATTERN-ERROR-L10N-001

## Core Rule

All user-facing errors must be localized to Ukrainian (`uk-UA`) by default.

English can be kept only as fallback for logs/internal diagnostics, not for end-user UI/API messages.

## Error Handling Rules

- use a unified error contract for API responses
- return stable machine-readable error codes
- separate internal technical detail from user-facing message
- never expose stack traces, secrets, or infrastructure details to clients

## Localization Rules

- every business/domain error code must map to a Ukrainian message
- validation errors must return Ukrainian field-level text
- payment and booking failures must always have clear Ukrainian guidance for next steps

## Suggested Error Contract

```json
{
  "code": "booking.slot_unavailable",
  "message": "Обраний час вже недоступний. Будь ласка, оберіть інший слот.",
  "details": null,
  "traceId": "00-...-..."
}
```

## Implementation Notes

- keep messages in localization resources, not hardcoded in handlers
- standardize error mapping in middleware/filter layer
- log technical exception details separately from localized user text

