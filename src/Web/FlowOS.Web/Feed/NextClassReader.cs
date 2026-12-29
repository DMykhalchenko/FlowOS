// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

/// <summary>
/// The class to offer a person who attended one and has nothing booked (D52-X108). <paramref name="AfterSlotId"/> and
/// <paramref name="AfterEndUtc"/> are the attended class the offer follows: a surface that can be dismissed keys on them.
/// </summary>
public sealed record NextClass(
    Guid SlotId, string Title, DateTimeOffset StartUtc, string? DisciplineKey, string? LeaderName, Guid AfterSlotId, DateTimeOffset AfterEndUtc);

public interface INextClassReader
{
    /// <summary>Null when no class was attended in the last <see cref="NextClassReader.After"/>, when that class was confidential, when something is already booked ahead, or when there is nothing to offer.</summary>
    Task<NextClass?> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}

// ADR-0014: a fresh DI child scope per call; it runs beside the feed's own loader.
internal sealed class NextClassReader(IServiceScopeFactory scopeFactory, TimeProvider clock) : INextClassReader
{
    public static readonly TimeSpan After = TimeSpan.FromDays(14);

    internal const int LookAheadDays = 60;

    // How many dates of one tier are asked for a free place before the next tier is tried.
    private const int Tried = 10;

    private static readonly string Confirmed = BookingStatus.Confirmed.ToString();

    public async Task<NextClass?> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var bookings = services.GetRequiredService<IStudentBookingClient>();

        var upcoming = await bookings.GetUpcomingBookingsAsync(actorId, cancellationToken).ConfigureAwait(false);
        if (upcoming.Any(b => !b.SlotCancelled && b.EndUtc > now))
            return null;

        // A class that has started stands in the history, so the one running now is «booked», not «attended».
        var history = await bookings.GetBookingHistoryAsync(actorId, cancellationToken).ConfigureAwait(false);
        var confirmed = history.Where(b => b.Status == Confirmed && !b.SlotCancelled).ToList();
        if (confirmed.Any(b => b.EndUtc > now))
            return null;

        var recent = confirmed.Where(b => b.EndUtc > now - After).OrderByDescending(b => b.EndUtc).ToList();
        if (await LastAttendedAsync(services, actorId, recent, cancellationToken).ConfigureAwait(false) is not { } attended)
            return null;

        var slots = services.GetRequiredService<IScheduleSlotRepository>();
        // Nothing is offered after a confidential class, as nothing is asked after one (D52-K24).
        if (await slots.FindByIdAsync(new ScheduleSlotId(attended.SlotId), cancellationToken).ConfigureAwait(false) is not { IsConfidential: false } slot)
            return null;

        var open = (await services.GetRequiredService<GetPublicOpenSlotsHandler>()
                .HandleAsync(new GetPublicOpenSlotsQuery(now, now.AddDays(LookAheadDays), HideLevel: HidingLevels.Catalogue), cancellationToken)
                .ConfigureAwait(false))
            // A class the person leads cannot be booked by them (booking.instructor_cannot_book_own_class).
            .Where(s => !s.Confidential && s.StartUtc > now && s.SlotId != attended.SlotId && s.InstructorActorId != actorId.Value && s.OwnerActorId != actorId.Value)
            .OrderBy(s => s.StartUtc)
            .ToList();

        if (await FirstWithRoomAsync(services, Tiers(open, slot, attended), cancellationToken).ConfigureAwait(false) is not { } next)
            return null;

        return new NextClass(next.SlotId, next.Title, next.StartUtc, next.Discipline,
            await LeaderNameAsync(services, next, cancellationToken).ConfigureAwait(false), attended.SlotId, attended.EndUtc);
    }

    // The same series, then the same teacher, then the same space.
    private static IEnumerable<IReadOnlyList<PublicSlotDto>> Tiers(IReadOnlyList<PublicSlotDto> open, ScheduleSlot slot, EnrichedBookingDto attended)
    {
        if (slot.RecurrenceGroupId is { } series)
            yield return [.. open.Where(s => s.RecurrenceGroupId == series)];

        var teacher = attended.InstructorActorId ?? (slot.Owner.Kind == SlotOwnerKind.Practitioner ? slot.Owner.Id : null);
        if (teacher is { } actor)
            yield return [.. open.Where(s => (s.InstructorActorId ?? s.OwnerActorId) == actor)];
        else if (!string.IsNullOrWhiteSpace(attended.InstructorDisplayName))
            // A roster teacher with no account is only known inside their space.
            yield return [.. open.Where(s => s.TenantId == slot.TenantId?.Value && s.InstructorDisplayName == attended.InstructorDisplayName)];

        if (slot.TenantId is { } space)
            yield return [.. open.Where(s => s.TenantId == space.Value)];
    }

    private static async Task<EnrichedBookingDto?> LastAttendedAsync(
        IServiceProvider services, PlatformActorId actorId, IReadOnlyList<EnrichedBookingDto> newestFirst, CancellationToken cancellationToken)
    {
        var attendance = services.GetRequiredService<ISlotAttendanceProjectionClient>();
        var outcomes = new Dictionary<Guid, IReadOnlyDictionary<Guid, SlotAttendanceOutcome>>();
        foreach (var booking in newestFirst)
        {
            if (!outcomes.TryGetValue(booking.TenantId, out var perSlot))
            {
                Guid[] ids = [.. newestFirst.Where(b => b.TenantId == booking.TenantId).Select(b => b.SlotId).Distinct()];
                outcomes[booking.TenantId] = perSlot = await attendance.ForSlotsAsync(booking.TenantId, ids, cancellationToken).ConfigureAwait(false);
            }

            if (perSlot.TryGetValue(booking.SlotId, out var outcome) && outcome.MarkFor(actorId.Value) == ViewerAttendanceMark.Attended)
                return booking;
        }

        return null;
    }

    private static async Task<PublicSlotDto?> FirstWithRoomAsync(
        IServiceProvider services, IEnumerable<IReadOnlyList<PublicSlotDto>> tiers, CancellationToken cancellationToken)
    {
        var counts = services.GetRequiredService<IBookingRepository>();
        foreach (var tier in tiers)
        {
            var dates = tier.Take(Tried).ToList();
            if (dates.Count == 0)
                continue;

            var taken = await counts.CountConfirmedForSlotsAsync([.. dates.Select(s => new SlotId(s.SlotId))], cancellationToken).ConfigureAwait(false);
            if (dates.FirstOrDefault(s => s.Capacity <= 0 || taken.GetValueOrDefault(new SlotId(s.SlotId)) < s.Capacity) is { } free)
                return free;
        }

        return null;
    }

    // A class in no space has no roster entry, so the teacher's name is on their profile.
    private static async Task<string?> LeaderNameAsync(IServiceProvider services, PublicSlotDto next, CancellationToken cancellationToken)
    {
        if (next.InstructorDisplayName is { Length: > 0 } name)
            return name;
        if (next.OwnerActorId is not { } owner)
            return null;

        var profiles = await services.GetRequiredService<IPractitionerProfileRepository>()
            .GetByActorIdsAsync([new PlatformActorId(owner)], cancellationToken).ConfigureAwait(false);
        return profiles.FirstOrDefault()?.DisplayName;
    }
}
