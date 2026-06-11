# Error Handling

Trace ID: TRC-ERROR-HANDLING-001

## Core Model

- `Result` for non-value outcomes.
- `Result<T>` for value outcomes.
- `Error` contains machine-readable metadata.
- `ErrorCode` is stable, version-safe string code.
- `ErrorType` classifies failure category.

## ErrorType

- `Domain`
- `Validation`
- `Authorization`
- `Integration`
- `Infrastructure`
- `Conflict`
- `NotFound`

## Rules

- Expected failures return `Result` / `Result<T>`.
- Unexpected failures throw exceptions.
- Domain layer must never return localized text.
- Errors must have stable codes.
- Errors must be localizable at API/UI/message layer.

## Example Codes

- `booking.class_is_full`
- `membership.expired`
- `tenant.suspended`
- `payment.already_processed`
- `auth.forbidden`
- `integration.liqpay.signature_invalid`

## Examples

Domain return:
- `Result.Fail(Error("booking.class_is_full", ErrorType.Domain))`

API/UI mapping:
- code `booking.class_is_full` -> `uk-UA` user message
- code remains unchanged across languages
