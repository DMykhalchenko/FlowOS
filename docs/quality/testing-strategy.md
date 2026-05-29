# Testing Strategy

## Core Requirement

All code must be testable in an isolated environment.

Prefer designs with explicit dependencies and clear seams for unit/integration testing.

## Test Levels

- unit tests for domain rules
- integration tests for EF Core and repository behavior
- integration tests for payment webhook validation
- integration tests for tenant isolation
- component/UI tests where useful

## Test Double Policy

- use `NSubstitute` for test doubles where mocking/substitution is required
- do not use `Moq`

## Mandatory Cases

- critical tenant-scoped queries must have isolation tests
- payment callback signature validation must be tested
- duplicate payment callback idempotency must be tested

## Quality Gate

A change is not complete when behavior changed and tests were not updated or justified.

A change is also not complete if new code is hard to run in isolated tests.
