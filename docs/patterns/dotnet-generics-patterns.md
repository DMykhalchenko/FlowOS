# .NET Generics Patterns

Trace ID: TRC-PATTERN-GENERICS-001

## Purpose

Encourage intentional use of .NET generics to improve reuse, type safety, and module consistency.

## Where to Use Generics

- base result/response models (`Result<T>`, `PagedResult<T>`)
- repository/query abstractions where reuse is clear
- pipeline behaviors and handlers with type constraints
- domain event wrappers and dispatch contracts

## Rules

- prefer generics over object-based abstractions
- keep generic abstractions meaningful and bounded
- avoid over-abstracting business-specific logic into generic layers
- enforce constraints (`where T : ...`) when needed for safety

## Anti-Patterns

- generic abstractions that hide business intent
- generic base classes used only once
- reflection-heavy generic magic for core transactional paths

