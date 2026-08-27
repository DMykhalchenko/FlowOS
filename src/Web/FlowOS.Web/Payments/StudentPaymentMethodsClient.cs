// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Web.Payments;

public interface IStudentPaymentMethodsClient
{
    Task<bool> HasStoredPaymentMethodsAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken);

    /// The caller's own Active stored cards (Revoked rows are never re-shown — INV-PAY-007/008), for the
    /// student «Оплата» settings list. Empty when the actor has no linked CRM client in this tenant.
    Task<IReadOnlyList<StoredPaymentMethodDto>> GetStoredMethodsAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken);

    /// Revokes one of the caller's own stored cards. Returns false (a no-op) when the actor has no
    /// linked client or the method is not one of that client's own — the revoke command is client-scoped,
    /// so a card belonging to another client in the same tenant is StoredMethodNotFound (#2364/DEC-067).
    Task<bool> RevokeStoredMethodAsync(Guid tenantId, Guid actorId, Guid methodId, CancellationToken cancellationToken);
}

// #2296/DEC-067 — replaces the #2272 UI-local constant (Student/SettingsPage.razor's
// _hasStoredPaymentMethods) with a real read. Direct Web-composition of CRM's client-link lookup plus
// the Payments module's recipient-scoped query, mirroring PersonalNotificationsClient (#1964): a
// student is not a Payments-module concept on its own, only via the CRM client it's linked to in this
// tenant (single-studio-first — see FlowOSUser.TenantId).
//
// #2364 — adds the list + revoke entry points the «Оплата» panel needs. Every operation first resolves
// the caller's own PaymentClientId, so a student can only see and revoke their own cards, never another
// client's in the same tenant (the revoke handler is scoped by tenant, not by client).
// SCOPE ISOLATION (ADR-0014, #2453/#2454). Every operation resolves its handlers and repository from a
// FRESH DI child scope instead of constructor-injecting them. Constructor-injected, they came from the
// CIRCUIT's scope — one DbContext shared by every component on screen — so this client racing any other
// component's query threw "A second operation was started on this context instance" and the settings
// page rendered the ErrorBoundary instead of itself.
//
// That was not hypothetical, and it was not pre-existing: it was found by #2583 adding a single await to
// the shell's initialisation, which was enough to change the interleaving and make SettingsPage's own
// payments read overlap with its neighbour's. The bug was already loaded; the new await pulled the
// trigger. A latent race is a race, so this client is migrated rather than the await backed out — and
// the guard-test allowlist shrinks by one.
public sealed class StudentPaymentMethodsClient : IStudentPaymentMethodsClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public StudentPaymentMethodsClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<bool> HasStoredPaymentMethodsAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var (tenant, clientId) = await ResolveClientAsync(scope, tenantId, actorId, cancellationToken).ConfigureAwait(false);
        if (clientId is null)
            return false;

        var hasActiveMethod = scope.ServiceProvider.GetRequiredService<GetHasActiveStoredPaymentMethodQueryHandler>();
        return await hasActiveMethod.HandleAsync(
            new GetHasActiveStoredPaymentMethodQuery(tenant, clientId.Value),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<StoredPaymentMethodDto>> GetStoredMethodsAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var (tenant, clientId) = await ResolveClientAsync(scope, tenantId, actorId, cancellationToken).ConfigureAwait(false);
        if (clientId is null)
            return [];

        var methodsByClient = scope.ServiceProvider.GetRequiredService<GetStoredPaymentMethodsByClientQueryHandler>();
        var methods = await methodsByClient.HandleAsync(
            new GetStoredPaymentMethodsByClientQuery(tenant, clientId.Value),
            cancellationToken).ConfigureAwait(false);

        return methods
            .Where(m => m.Status == nameof(StoredPaymentMethodStatus.Active))
            .ToList();
    }

    public async Task<bool> RevokeStoredMethodAsync(Guid tenantId, Guid actorId, Guid methodId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var (tenant, clientId) = await ResolveClientAsync(scope, tenantId, actorId, cancellationToken).ConfigureAwait(false);
        if (clientId is null)
            return false;

        try
        {
            var revoke = scope.ServiceProvider.GetRequiredService<RevokeStoredPaymentMethodHandler>();
            await revoke.HandleAsync(
                new RevokeStoredPaymentMethodCommand(new StoredPaymentMethodId(methodId), tenant, clientId.Value),
                cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (InvalidOperationException)
        {
            // Not the caller's card (or already gone) — the command is client-scoped, so this is the
            // ownership boundary firing, not an error to surface as a stack trace.
            return false;
        }
    }

    // #4638 — must resolve through the SAME policy the write side uses (IPaymentPayerResolver), not a
    // hand-built CRM-kind id: a payment billed via the actor-preferred branch (the common case, once this
    // client has a linked actor) is written under a PlatformActor-kind PaymentClientId, and a CRM-kind
    // lookup here could never find it. That mismatch was the live bug — cards paid for via checkout were
    // invisible in this exact panel.
    private static async Task<(TenantId Tenant, PaymentClientId? ClientId)> ResolveClientAsync(
        AsyncServiceScope scope, Guid tenantId, Guid actorId, CancellationToken cancellationToken)
    {
        var clients = scope.ServiceProvider.GetRequiredService<IClientRepository>();
        var tenant = new TenantId(tenantId);
        var linkedClient = await clients.FindByLinkedActorAsync(tenant, new PlatformActorId(actorId), cancellationToken).ConfigureAwait(false);
        if (linkedClient is null)
            return (tenant, null);

        var payerResolver = scope.ServiceProvider.GetRequiredService<IPaymentPayerResolver>();
        var clientId = await payerResolver.ResolveFromCrmClientAsync(tenant, linkedClient.Id.Value, cancellationToken).ConfigureAwait(false);
        return (tenant, clientId);
    }
}
