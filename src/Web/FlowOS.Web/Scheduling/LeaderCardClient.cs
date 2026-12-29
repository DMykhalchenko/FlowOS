// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Scheduling;

/// <summary>One DI scope per call (ADR-0014).</summary>
public sealed class LeaderCardClient : ILeaderCardClient
{
    private const int MonthsBefore = 2;

    private readonly IServiceScopeFactory _scopes;

    public LeaderCardClient(IServiceScopeFactory scopes) => _scopes = scopes;

    public async Task<LeaderCardDto?> GetAsync(TenantId tenantId, Guid leaderId, CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;

        // The roster of THIS space is the authority: a leader of another space, or an archived one, is not on it.
        var leaders = await services.GetRequiredService<IStudioInstructorClient>().GetLeadersAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (leaders.FirstOrDefault(l => l.Id == leaderId) is not { } leader)
            return null;

        var time = services.GetRequiredService<StudioTime>();
        var now = time.UtcNow;
        var today = time.Today;
        var weekStart = time.StartOfDay(LeaderWeek.Monday(today));
        var firstMonth = new DateTime(today.Year, today.Month, 1).AddMonths(-MonthsBefore);
        var from = time.StartOfDay(firstMonth);

        var slots = services.GetRequiredService<IScheduleSlotRepository>();
        var instructor = new StudioInstructorId(leaderId);
        var past = (await slots.GetInWindowAsync(tenantId, from, now, cancellationToken).ConfigureAwait(false))
            .Where(s => s.InstructorId == instructor && s.Status is ScheduleSlotStatus.BookingOpen or ScheduleSlotStatus.Paused or ScheduleSlotStatus.Alarm)
            .ToList();
        var ahead = await slots.GetFutureForInstructorAsync(tenantId, instructor, now, cancellationToken).ConfigureAwait(false);

        var schedule = past.Where(s => s.ScheduledRange.StartUtc >= weekStart).Concat(ahead).ToList();
        var booked = await services.GetRequiredService<IBookingRepository>()
            .CountConfirmedForSlotsAsync([.. schedule.Select(s => new SlotId(s.Id.Value))], cancellationToken).ConfigureAwait(false);
        var came = await services.GetRequiredService<IActOccurrenceRepository>()
            .CountPresentStudentsBySlotsAsync(tenantId, [.. past.Select(s => s.Id.Value)], cancellationToken).ConfigureAwait(false);
        var halls = (await services.GetRequiredService<IHallRepository>().GetByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false))
            .ToDictionary(h => h.Id, h => h.Name);
        var studio = await services.GetRequiredService<ITenantRepository>().FindAsync(tenantId, cancellationToken).ConfigureAwait(false);

        LeaderCardClass ToClass(ScheduleSlot slot) => new(
            slot.Id.Value,
            slot.ScheduledRange.StartUtc,
            slot.Title,
            slot.HallId is { } hall ? halls.GetValueOrDefault(hall) : null,
            slot.Capacity,
            booked.GetValueOrDefault(new SlotId(slot.Id.Value)),
            came.TryGetValue(slot.Id.Value, out var present) ? present : null);

        string? slug = null;
        DateTimeOffset? since = null;
        if (leader.LinkedActorId is { } linked)
        {
            var actor = new PlatformActorId(linked);
            var profile = await services.GetRequiredService<IPractitionerProfileRepository>().FindByActorAsync(actor, cancellationToken).ConfigureAwait(false);
            // The page itself decides whether it answers (suspended, locked account); a slug that looks like a phone is never put in an address.
            if (profile is { IsLinkable: true }
                && await services.GetRequiredService<GetPublicProfileBySlugHandler>().HandleAsync(new GetPublicProfileBySlugQuery(profile.Slug.Value), cancellationToken).ConfigureAwait(false) is not null)
                slug = profile.Slug.Value;

            var live = await services.GetRequiredService<IStudioCollaborationRepository>().GetLiveByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);
            since = live.FirstOrDefault(c => c.PractitionerActorId == actor)?.ActivatedAt;
        }

        return new LeaderCardDto(
            leader,
            studio?.Name ?? string.Empty,
            [.. schedule.Select(ToClass).OrderBy(c => c.StartUtc)],
            [.. past.Select(ToClass).Where(c => c.Came is not null).OrderByDescending(c => c.StartUtc)],
            slug,
            since);
    }
}
