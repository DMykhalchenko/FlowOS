# Coding Standards

Trace ID: TRC-CODING-STANDARDS-001

## C# Conventions

- clear, intention-revealing names
- small focused methods
- avoid unnecessary abstraction layers

## Naming Conventions

- business-oriented names for domain behavior
- stable error code naming (`context.reason`)
- avoid ambiguous abbreviations

## Async Conventions

- async for I/O-bound operations
- method suffix `Async` for asynchronous methods
- propagate cancellation tokens where appropriate

## Nullable Reference Types

- nullable reference types enabled
- nullability handled explicitly at boundaries

## Records vs Classes

- use records for immutable message-like models where appropriate
- use classes for mutable domain entities/aggregates

## Extension Methods

- use for clear reusable helpers
- avoid hiding business-critical behavior in obscure extension chains

## Analyzers

- maintain analyzer rules in CI
- treat critical analyzer warnings as quality issues

## Folder Structure

- keep module-first structure
- separate Domain/Application/Infrastructure/Contracts/Web per module

## Core Guidance

- prioritize readability
- optimize for maintainability
- keep solutions simple and explicit
