// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;

namespace FlowOS.Web.Payments;

// D52-X25 (#11364) — the person a payer's push goes to: a platform actor is itself, a CRM client is its linked account when it has one. A client with no
// account has no device to push to, and the e-mail the handlers already send stays the only channel for them.
public sealed class PayerPushActorResolver
{
    private readonly IClientRepository _clients;

    public PayerPushActorResolver(IClientRepository clients) => _clients = clients;

    public async Task<PlatformActorId?> ResolveAsync(PaymentClientId payer, TenantId tenantId, CancellationToken cancellationToken)
    {
        if (payer.AsPlatformActorId is { } actor)
            return actor;

        if (payer.AsCrmClientId is not { } crmClientId)
            return null;

        var client = await _clients.FindAsync(new CrmClientId(crmClientId), tenantId, cancellationToken).ConfigureAwait(false);
        return client?.LinkedActorId;
    }
}
