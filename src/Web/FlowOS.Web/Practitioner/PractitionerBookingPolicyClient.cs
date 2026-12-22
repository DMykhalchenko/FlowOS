// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Practitioner;

// ADR-0014: every operation resolves its handler/repository from a fresh DI child scope.
public sealed class PractitionerBookingPolicyClient : IPractitionerBookingPolicyClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PractitionerBookingPolicyClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<int> GetCancellationWindowHoursAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var profile = await scope.ServiceProvider.GetRequiredService<GetOwnPractitionerProfileHandler>()
            .HandleAsync(new GetOwnPractitionerProfileQuery(actorId), cancellationToken).ConfigureAwait(false);
        return profile?.CancellationWindowHours ?? PractitionerProfile.DefaultCancellationWindowHours;
    }

    public async Task SetCancellationWindowHoursAsync(PlatformActorId actorId, int hours, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SetPractitionerCancellationWindowHandler>()
            .HandleAsync(new SetPractitionerCancellationWindowCommand(actorId, hours), cancellationToken).ConfigureAwait(false);
    }
}
