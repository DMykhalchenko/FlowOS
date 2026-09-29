// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Practitioner;

// #6311 — the teacher's own cancellation window for bookings on the venue-less classes they own. Its own
// small client rather than two more members of IPractitionerClient: that interface has a dozen hand-rolled
// test fakes, and a policy read that only one settings row and the cancel path need should not touch them.
public interface IPractitionerBookingPolicyClient
{
    // The teacher's window in hours; the default when they never set one, or have no profile at all.
    Task<int> GetCancellationWindowHoursAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    Task SetCancellationWindowHoursAsync(PlatformActorId actorId, int hours, CancellationToken cancellationToken);
}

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
