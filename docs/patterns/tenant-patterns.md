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

## Integration Query and Write Patterns

All external provider configurations are tenant-owned. The following patterns are mandatory for any query or write involving integration provider data.

### Provider config lookup

```csharp
// Correct — TenantId is always first
var config = await _integrationRepo
    .GetProviderConfigAsync(tenantId, Provider.Meta);

// NEVER — cross-tenant config lookup
var config = await _integrationRepo
    .GetProviderConfigAsync(Provider.Meta);  // missing TenantId
```

### Capability check before provider operation

```csharp
// Check feature flag + provider enabled for tenant before any provider API call
if (!await _capabilityRegistry.IsEnabledAsync(tenantId, ExternalCapability.Meta))
    throw new InvalidOperationException("integration.meta.not_enabled");
```

### Writing provider settings

```csharp
// Provider settings writes must assert TenantId ownership
public sealed class UpdateIntegrationSettingsCommand : ITenantOwned
{
    public TenantId TenantId { get; init; }
    public Provider Provider { get; init; }
    // ... settings fields
}
```

### Multi-tenant webhook routing

When a webhook arrives without tenant context in the URL path, resolve tenant from the payload's idempotency key or a provider-registered mapping — never by iterating all tenants. Fail the request if tenant cannot be resolved.

## Testing Pattern

Every critical tenant-scoped query requires a tenant-isolation test:

- positive case for current tenant
- negative case for different tenant
