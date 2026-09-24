// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Attendance;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Profile;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Feed;

// Teacher «Актуальне» commitments (#2100): the teacher's OWN led classes — past attended + future
// scheduled, non-cancelled — the practitioner-facet analogue of StudentCommitmentFeedSource. The
// «Розклад» lens keeps showing forward booking-open slots; this is the commitment timeline.
internal sealed class TeacherCommitmentFeedSource
{
    // #3200 / #2721 / ADR-0014 — NOTHING circuit-lifetime is held here (see HostCommitmentFeedSource for
    // the full reasoning): this is the teacher-facet arm of the SAME «Актуальне» ActualLoader that raced
    // the ring build's Pro-entitlement read on the circuit PlatformDbContext and lost silently (#3200).
    // Each load runs in its own child scope.
    private readonly IServiceScopeFactory _scopeFactory;

    public TeacherCommitmentFeedSource(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to)
    {
        // ONE private scope for the whole load (unit-of-work granularity, ADR-0014).
        await using var scope = _scopeFactory.CreateAsyncScope();
        var feed = scope.ServiceProvider.GetRequiredService<GetTeacherCommitmentsHandler>();
        var tenants = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
        var halls = scope.ServiceProvider.GetRequiredService<IHallRepository>();
        // #5565 — resolves its own child scope per operation, so this does not put a
        // circuit-lifetime DbContext back in the load (ADR-0014).
        var personAvatar = scope.ServiceProvider.GetRequiredService<IPersonAvatarClient>();
        var attendance = scope.ServiceProvider.GetRequiredService<ISlotAttendanceProjectionClient>();
        var taxonomy = scope.ServiceProvider.GetRequiredService<IDisciplineTaxonomyReader>();

        var slots = await feed
            .HandleAsync(new GetTeacherCommitmentsQuery(actorId, from, to), CancellationToken.None)
            .ConfigureAwait(false);
        // #3110 — the teacher's past OWN led class carries its attendance count (their own class, their
        // business, §6c). ResolveAttendedCounts groups by tenant, since a teacher's classes span studios.
        var attended = await FeedSlotMapper
            .ResolveAttendedCountsAsync(slots, attendance, DateTimeOffset.UtcNow, CancellationToken.None)
            .ConfigureAwait(false);
        return await FeedSlotMapper.MapAsync(slots, tenants, halls, personAvatar, CancellationToken.None, attended, taxonomy).ConfigureAwait(false);
    }
}
