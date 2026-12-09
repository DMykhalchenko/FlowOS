// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using FlowOS.Modules.Scheduling.Application.Queries;

namespace FlowOS.Web.Leasing;

// «Шукаю зал» (D52-X63u, #12320 layer 9): a hall of a space became available — it opened for rent, or a confirmed rental of it was cancelled — and the open requests of that city that it fits are told, once each.
// Composed in the host: the fit reads the hall's capacity (Scheduling) and its terms (Leasing) and the space's city (Platform); Leasing keeps «open, not older than the event, told once, no live offer».
// Not told: a teacher who cancelled it themselves, a teacher who teaches at that space (their own hall), a request that began after the hall opened (the handler's no-retroactive rule).
internal sealed class HallSeekMatchService(IServiceProvider services)
{
    public async Task<int> HallOpenedAsync(TenantId tenant, Guid hallId, DateTimeOffset eventAtUtc, CancellationToken cancellationToken) =>
        await TellAsync(tenant, hallId, HallSeekNoticeTrigger.HallOpened, eventAtUtc, window: null, except: null, cancellationToken).ConfigureAwait(false);

    public async Task<int> WindowFreedAsync(
        TenantId tenant, Guid hallId, DateTimeOffset startUtc, DateTimeOffset endUtc, DateTimeOffset eventAtUtc, PlatformActorId canceller, CancellationToken cancellationToken) =>
        await TellAsync(tenant, hallId, HallSeekNoticeTrigger.WindowFreed, eventAtUtc, (startUtc, endUtc), canceller, cancellationToken).ConfigureAwait(false);

    private async Task<int> TellAsync(
        TenantId tenant, Guid hallId, HallSeekNoticeTrigger trigger, DateTimeOffset eventAtUtc, (DateTimeOffset Start, DateTimeOffset End)? window,
        PlatformActorId? except, CancellationToken cancellationToken)
    {
        if (!services.GetRequiredService<IReleaseFlagGate>().IsEnabled(ReleaseFlags.LeasingSeekHall))
            return 0;

        if (await SpaceHallSeekClient.ResolveSpaceAsync(services, tenant, cancellationToken).ConfigureAwait(false) is not { } space
            || space.Halls.FirstOrDefault(h => h.HallId == hallId) is not { } hall)
            return 0;

        var requests = await services.GetRequiredService<ListOpenHallSeekRequestsInCitiesHandler>()
            .HandleAsync(new ListOpenHallSeekRequestsInCitiesQuery([space.CitySlug]), cancellationToken).ConfigureAwait(false);
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        var tell = services.GetRequiredService<TellHallSeekHallAvailableHandler>();
        var instructors = services.GetRequiredService<IStudioInstructorRepository>();

        var ownTeachers = (await instructors.GetByLinkedActorIdsAsync([.. requests.Select(r => r.TeacherActorId).Distinct()], cancellationToken).ConfigureAwait(false))
            .Where(i => i.TenantId == tenant && i.LinkedActorId is not null).Select(i => i.LinkedActorId!.Value).ToHashSet();

        var told = 0;
        foreach (var request in requests)
        {
            if (request.TeacherActorId == except || SpaceHallSeekClient.FittingHalls(request, [hall], space.Zone).Count == 0)
                continue;

            if (window is { } freed && !HallSeekWindowFit.Holds(request.When, request.Duration, freed.Start, freed.End, now, space.Zone))
                continue;

            if (ownTeachers.Contains(request.TeacherActorId))
                continue;

            if (await tell.HandleAsync(new TellHallSeekHallAvailableCommand(HallSeekRequestId.From(request.Id), hallId, trigger, eventAtUtc, window?.End), cancellationToken).ConfigureAwait(false))
                told++;
        }

        return told;
    }
}
