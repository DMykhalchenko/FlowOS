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
public sealed class StudentPaymentMethodsClient : IStudentPaymentMethodsClient
{
    private readonly GetHasActiveStoredPaymentMethodQueryHandler _hasActiveMethod;
    private readonly GetStoredPaymentMethodsByClientQueryHandler _methodsByClient;
    private readonly RevokeStoredPaymentMethodHandler _revoke;
    private readonly IClientRepository _clients;

    public StudentPaymentMethodsClient(
        GetHasActiveStoredPaymentMethodQueryHandler hasActiveMethod,
        GetStoredPaymentMethodsByClientQueryHandler methodsByClient,
        RevokeStoredPaymentMethodHandler revoke,
        IClientRepository clients)
    {
        _hasActiveMethod = hasActiveMethod;
        _methodsByClient = methodsByClient;
        _revoke = revoke;
        _clients = clients;
    }

    public async Task<bool> HasStoredPaymentMethodsAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken)
    {
        var (tenant, clientId) = await ResolveClientAsync(tenantId, actorId, cancellationToken).ConfigureAwait(false);
        if (clientId is null)
            return false;

        return await _hasActiveMethod.HandleAsync(
            new GetHasActiveStoredPaymentMethodQuery(tenant, clientId.Value),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<StoredPaymentMethodDto>> GetStoredMethodsAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken)
    {
        var (tenant, clientId) = await ResolveClientAsync(tenantId, actorId, cancellationToken).ConfigureAwait(false);
        if (clientId is null)
            return [];

        var methods = await _methodsByClient.HandleAsync(
            new GetStoredPaymentMethodsByClientQuery(tenant, clientId.Value),
            cancellationToken).ConfigureAwait(false);

        return methods
            .Where(m => m.Status == nameof(StoredPaymentMethodStatus.Active))
            .ToList();
    }

    public async Task<bool> RevokeStoredMethodAsync(Guid tenantId, Guid actorId, Guid methodId, CancellationToken cancellationToken)
    {
        var (tenant, clientId) = await ResolveClientAsync(tenantId, actorId, cancellationToken).ConfigureAwait(false);
        if (clientId is null)
            return false;

        try
        {
            await _revoke.HandleAsync(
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

    private async Task<(TenantId Tenant, PaymentClientId? ClientId)> ResolveClientAsync(
        Guid tenantId, Guid actorId, CancellationToken cancellationToken)
    {
        var tenant = new TenantId(tenantId);
        var linkedClient = await _clients.FindByLinkedActorAsync(tenant, new PlatformActorId(actorId), cancellationToken).ConfigureAwait(false);
        return (tenant, linkedClient is null ? null : new PaymentClientId(linkedClient.Id.Value));
    }
}
