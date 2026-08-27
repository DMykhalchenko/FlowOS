// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Web.Payments;

// #4638 — the ONE place that decides which identity space a payment is billed under, replacing four
// call sites that each re-implemented (and disagreed about) this policy. Lives in the Web layer because
// it joins CRM and Payments (Payments must not reference CRM), the same rule every other cross-module
// composition here follows (#1904).
public interface IPaymentPayerResolver
{
    // Payments bills the platform actor linked to this CRM client when one exists — the id the student's
    // own booking/checkout flow uses — and the CRM client id otherwise, which is the same rule the
    // host-added settlement path follows (#3416). Choosing differently would file a settlement and the
    // order it settles under two different people.
    Task<PaymentClientId> ResolveFromCrmClientAsync(TenantId tenantId, Guid crmClientId, CancellationToken cancellationToken);

    // The same policy from the other direction, for a caller that starts from a logged-in actor rather
    // than a CRM client row (e.g. opening a checkout). The policy above already prefers the actor whenever
    // a link exists, and there is nothing else to prefer when it doesn't — so this always bills the actor.
    Task<PaymentClientId> ResolveFromActorAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken);
}

public sealed class PaymentPayerResolver : IPaymentPayerResolver
{
    private readonly IClientRepository _clients;

    public PaymentPayerResolver(IClientRepository clients) => _clients = clients;

    public async Task<PaymentClientId> ResolveFromCrmClientAsync(TenantId tenantId, Guid crmClientId, CancellationToken cancellationToken)
    {
        var client = await _clients.FindAsync(new ClientId(crmClientId), tenantId, cancellationToken).ConfigureAwait(false);
        return client?.LinkedActorId is { } actorId
            ? PaymentClientId.ForPlatformActor(actorId)
            : PaymentClientId.ForCrmClient(crmClientId);
    }

    public Task<PaymentClientId> ResolveFromActorAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken)
        => Task.FromResult(PaymentClientId.ForPlatformActor(actorId));
}
