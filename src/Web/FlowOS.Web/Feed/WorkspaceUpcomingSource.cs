// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Student;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Feed;

// #5605 — the Student workspace's «coming up in your disciplines» widget (docs/ui/pages/workspace/spec.md
// → Upcoming widget). Slot-projected discovery, filtered by the student's own disciplines.
public interface IWorkspaceUpcomingSource
{
    Task<IReadOnlyList<IEventFeedItem>> GetAsync(PlatformActorId actorId, TenantId? viewerTenantId, CancellationToken cancellationToken);
}

internal sealed class WorkspaceUpcomingSource : IWorkspaceUpcomingSource
{
    internal const int MaxItems = 3;
    internal static readonly TimeSpan Window = TimeSpan.FromDays(14);

    private readonly IStudentClient _students;
    private readonly DiscoveryFeedSource _discovery;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _clock;
    private readonly ILogger<WorkspaceUpcomingSource> _logger;

    public WorkspaceUpcomingSource(
        IStudentClient students,
        DiscoveryFeedSource discovery,
        IServiceScopeFactory scopeFactory,
        TimeProvider clock,
        ILogger<WorkspaceUpcomingSource> logger)
    {
        _students = students;
        _discovery = discovery;
        _scopeFactory = scopeFactory;
        _clock = clock;
        _logger = logger;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(PlatformActorId actorId, TenantId? viewerTenantId, CancellationToken cancellationToken)
    {
        try
        {
            var profile = await _students.GetOwnProfileAsync(actorId, cancellationToken).ConfigureAwait(false);

            // An EMPTY discipline filter means UNFILTERED to GetPublicOpenSlotsQuery (it also backs the
            // followed cells), so a student with no disciplines must stop here — otherwise every class
            // on the platform would appear under a heading promising the student's own.
            if (profile is null || profile.DisciplinePreferences.Count == 0)
                return [];

            var now = _clock.GetUtcNow();
            var slots = await _discovery
                .GetAsync(now, now + Window, cancellationToken, disciplineFilter: profile.DisciplinePreferences, viewerTenantId: viewerTenantId)
                .ConfigureAwait(false);

            var upcoming = NearestPerTeacher(slots.Where(s => s.StartUtc >= now), MaxItems);
            return await EnrichBookedCountsAsync(upcoming, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A launcher must not fail because a preview did — the widget degrades to its empty line.
            _logger.LogWarning(ex, "Workspace upcoming widget failed to load for {ActorId}", actorId.Value);
            return [];
        }
    }

    // #6351 — one row per teacher: that teacher's soonest slot, then the cap. Deduping BEFORE the cap is
    // what keeps a teacher with a weekly class from filling every row with the same class on different
    // days and pushing a second teacher off the list. A slot with no named instructor has no teacher to
    // repeat, so it keys on itself and is never merged.
    internal static IReadOnlyList<DiscoverySlotFeedItemDto> NearestPerTeacher(
        IEnumerable<DiscoverySlotFeedItemDto> slots, int max) =>
        [.. slots
            .OrderBy(s => s.StartUtc)
            .DistinctBy(s => s.InstructorActorId ?? s.SlotId)
            .Take(max)];

    // #5794 — same shape as DefaultActiveFeedStore.EnrichBookedCountsAsync: DiscoveryFeedSource itself
    // carries no booking read (ADR-0014 — it stays a pure slot-discovery join), so this widget was
    // rendering "N місць" total-only for every card, silently ignoring existing bookings. Batch-count
    // confirmed bookings for the (already capped, at most MaxItems) rows in a fresh child scope; a count
    // failure degrades to the un-enriched, total-only cards rather than throwing.
    private async Task<IReadOnlyList<IEventFeedItem>> EnrichBookedCountsAsync(
        IReadOnlyList<DiscoverySlotFeedItemDto> slots, CancellationToken cancellationToken)
    {
        if (slots.Count == 0)
            return [];

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var bookings = scope.ServiceProvider.GetRequiredService<IBookingRepository>();
            var slotIds = slots.Select(s => new SlotId(s.SlotId)).Distinct().ToList();
            var counts = await bookings.CountConfirmedForSlotsAsync(slotIds, cancellationToken).ConfigureAwait(false);
            return ApplyBookedCounts(slots, counts.ToDictionary(kv => kv.Key.Value, kv => kv.Value));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Workspace upcoming widget booked-count enrichment failed; rendering total-only capacities.");
            return slots;
        }
    }

    // Pure re-projection (extracted for a DB-free unit test, same shape as
    // DefaultActiveFeedStore.ApplyBookedCounts): a slot with no confirmed booking is absent from the map
    // and reads as 0 booked ("0 of N", the truth), never a fallback to the total-only "N місць" reading.
    internal static IReadOnlyList<IEventFeedItem> ApplyBookedCounts(
        IReadOnlyList<DiscoverySlotFeedItemDto> slots, IReadOnlyDictionary<Guid, int> bookedBySlot) =>
        [.. slots.Select(s => s with { CapacityBooked = bookedBySlot.GetValueOrDefault(s.SlotId) })];
}
