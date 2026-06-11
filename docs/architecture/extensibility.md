# Extensibility

Trace ID: TRC-EXTENSIBILITY-001


## Strategy

Use provider-based extensibility where variability is expected.

## Extensible Areas

- payment providers (LiqPay now; WayForPay/Monobank/Stripe later)
- notification channels (Telegram/Email/Messenger now; Viber/SMS/Push later)
- storage providers (Local now; R2/S3 later)
- social/integration providers (Meta/Google/Telegram)
- automation providers (Hangfire + n8n)
- AI providers (future)

## Principles

- Interface abstraction only where change is expected.
- No generic plugin marketplace system in MVP.
- Tenant-scoped provider settings.
- Capability flags for optional features.
- Contract tests mandatory for provider boundaries.

## Provider Registry Model

The provider registry is the central catalog of available external integration providers and their per-tenant configuration state.

### Registry contracts (Application layer interfaces)

```csharp
public interface IProviderCapabilityRegistry
{
    Task<bool> IsEnabledAsync(TenantId tenantId, ExternalCapability capability);
    Task<IReadOnlyList<ProviderStatus>> GetTenantProvidersAsync(TenantId tenantId);
}

public interface ITenantIntegrationRepository
{
    Task<TenantIntegration?> FindAsync(TenantId tenantId, Provider provider);
    Task SaveAsync(TenantIntegration integration);
    Task DeleteAsync(TenantId tenantId, Provider provider);
}
```

Infrastructure implements these interfaces. Domain and Application never read credentials directly — only Infrastructure resolves the encrypted token for provider API calls.

### Adding a new provider

To add a new external provider integration:

1. Add `Provider.<NewProvider>` enum value.
2. Add `ExternalCapability.<NewProvider>` flag in `feature-flags.md` and `ExternalCapability` enum.
3. Create `FlowOS.Modules.Integrations.Infrastructure.<NewProvider>/` — SDK dependency here only.
4. Implement `IProviderAdapter` for the new provider (connect, disconnect, refresh, webhook handler).
5. Implement `IWebhookSignatureValidator` for the provider's auth scheme.
6. Add `ProcessIntegrationWebhook` routing case for the new provider.
7. Add audit triggers for connect/disconnect/token events.
8. Add contract tests covering the adapter boundary.
9. Add the capability flag check in all command handlers that use this provider.
10. Document provider-specific rules in `docs/architecture/integration-guidelines.md`.

### Capability extension rules

- New capabilities must not be enabled by default for existing tenants — require explicit opt-in.
- Provider-specific settings (API keys, webhook secrets, OAuth scopes) are always stored in `TenantIntegration`, never in app config files.
- Credentials are encrypted using a key derivation from `TenantId` — two tenants never share a credential encryption key.
- A provider can be disabled per-tenant without removing its configuration (allows re-enable without reconfiguration).
- Removing a provider entirely (from the platform) requires a deprecation ADR, migration plan, and tenant notification.

## Anti-Pattern

- Over-engineered plugin framework before real variability pressure.
