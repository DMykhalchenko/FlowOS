# Tenant Patterns

## Mandatory Rules

- every tenant-owned entity has `TenantId`
- tenant-owned queries are tenant-scoped by default
- no fallback to unscoped queries in application services
- tenant context is resolved once per request and propagated explicitly

## Entity Pattern

```csharp
public interface ITenantOwned
{
    Guid TenantId { get; }
}
```

Use explicit interfaces or base types where it improves consistency.

## Query Pattern

- apply tenant filter in repository/query layer by default
- require explicit elevated path for cross-tenant operations
- log elevated operations with actor and reason

## Index Pattern

For natural uniqueness in tenant scope, prefer composite unique keys:

```text
TenantId + NaturalKey
```

## Testing Pattern

Every critical tenant-scoped query requires a tenant-isolation test:

- positive case for current tenant
- negative case for different tenant
