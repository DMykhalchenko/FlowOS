// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Payments;

public sealed class PractitionerPaymentRulesClient : IPractitionerPaymentRulesClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PractitionerPaymentRulesClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<PractitionerPaymentPolicyView> GetAsync(Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetPractitionerPaymentPolicyQueryHandler>()
            .HandleAsync(new GetPractitionerPaymentPolicyQuery(new PlatformActorId(actorId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task SetAsync(Guid actorId, PaymentTimingPolicy? timing, bool? cashAccepted, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SetPractitionerPaymentPolicyHandler>()
            .HandleAsync(new SetPractitionerPaymentPolicyCommand(new PlatformActorId(actorId), timing, cashAccepted), cancellationToken).ConfigureAwait(false);
    }
}
