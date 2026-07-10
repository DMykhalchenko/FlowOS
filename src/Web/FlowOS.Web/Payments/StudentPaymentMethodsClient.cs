using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Web.Payments;

public interface IStudentPaymentMethodsClient
{
    Task<bool> HasStoredPaymentMethodsAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken);
}

// #2296/DEC-067 — replaces the #2272 UI-local constant (Student/SettingsPage.razor's
// _hasStoredPaymentMethods) with a real read. Direct Web-composition of CRM's client-link lookup plus
// the Payments module's recipient-scoped query, mirroring PersonalNotificationsClient (#1964): a
// student is not a Payments-module concept on its own, only via the CRM client it's linked to in this
// tenant (single-studio-first — see FlowOSUser.TenantId).
public sealed class StudentPaymentMethodsClient : IStudentPaymentMethodsClient
{
    private readonly GetHasActiveStoredPaymentMethodQueryHandler _hasActiveMethod;
    private readonly IClientRepository _clients;

    public StudentPaymentMethodsClient(GetHasActiveStoredPaymentMethodQueryHandler hasActiveMethod, IClientRepository clients)
    {
        _hasActiveMethod = hasActiveMethod;
        _clients = clients;
    }

    public async Task<bool> HasStoredPaymentMethodsAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken)
    {
        var tenant = new TenantId(tenantId);
        var linkedClient = await _clients.FindByLinkedActorAsync(tenant, new PlatformActorId(actorId), cancellationToken).ConfigureAwait(false);
        if (linkedClient is null)
            return false;

        return await _hasActiveMethod.HandleAsync(
            new GetHasActiveStoredPaymentMethodQuery(tenant, new PaymentClientId(linkedClient.Id.Value)),
            cancellationToken).ConfigureAwait(false);
    }
}
