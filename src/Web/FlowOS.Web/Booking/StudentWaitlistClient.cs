// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Booking;

// #8147 — a class a person WAITS for, with their real place in the line: the data of the student's own «у черзі · N» row. A person waiting has no booking, so
// StudentCommitmentFeedSource (confirmed bookings only) had nothing to show; this is the read it needs, ready before the row (the row is drawn from the approved board).
public sealed record StudentQueuedEntryDto(
    Guid EntryId,
    Guid TenantId,
    string TenantName,
    Guid SlotId,
    string SlotTitle,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Place,
    string InstructorDisplayName = "");

public interface IStudentWaitlistClient
{
    // Every queue the person is in, across the studios they belong to, still ahead of «зараз» (a class that has begun is no longer one to wait for), earliest first.
    Task<IReadOnlyList<StudentQueuedEntryDto>> GetQueuedAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    // #8762 layer 9 — leaves one of the person's OWN queues. The entry is looked up among the person's own queued entries first, so an id that is not theirs leaves nothing (false).
    Task<bool> LeaveAsync(PlatformActorId actorId, Guid entryId, CancellationToken cancellationToken);
}

// Resolved per operation from a fresh DI child scope (ADR-0014): the feed loads this beside other components on one circuit, and overlapping reads must not share a DbContext.
public sealed class StudentWaitlistClient : IStudentWaitlistClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public StudentWaitlistClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<StudentQueuedEntryDto>> GetQueuedAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        // The actor is a person; a queue entry is stored under the per-studio CRM client they are (#2965), exactly as a booking is. No linked client ⇒ no queue.
        var clients = await sp.GetRequiredService<IClientRepository>()
            .GetByLinkedActorAcrossTenantsAsync(actorId, cancellationToken).ConfigureAwait(false);
        if (clients.Count == 0)
            return [];

        var places = await sp.GetRequiredService<GetClientWaitlistPlacesAcrossTenantsQueryHandler>()
            .HandleAsync(new GetClientWaitlistPlacesAcrossTenantsQuery([.. clients.Select(c => new ClientId(c.Id.Value))]), cancellationToken)
            .ConfigureAwait(false);
        if (places.Count == 0)
            return [];

        var slots = sp.GetRequiredService<IScheduleSlotRepository>();
        var tenants = sp.GetRequiredService<ITenantRepository>();
        var instructors = sp.GetRequiredService<IStudioInstructorRepository>();

        var slotsById = new Dictionary<Guid, Modules.Scheduling.Domain.Entities.ScheduleSlot?>();
        foreach (var place in places.DistinctBy(p => p.SlotId))
            slotsById[place.SlotId] = await slots
                .FindAsync(new ScheduleSlotId(place.SlotId), new TenantId(place.TenantId), cancellationToken).ConfigureAwait(false);

        var instructorIds = slotsById.Values.Where(s => s?.InstructorId is not null).Select(s => s!.InstructorId!.Value).Distinct().ToList();
        var instructorMap = instructorIds.Count == 0
            ? []
            : (await instructors.GetByIdsAsync(instructorIds, cancellationToken).ConfigureAwait(false)).ToDictionary(i => i.Id);

        var now = DateTimeOffset.UtcNow;
        var tenantNames = new Dictionary<Guid, string>();
        var result = new List<StudentQueuedEntryDto>(places.Count);
        foreach (var place in places)
        {
            // A queue for a class that cannot be read, has begun, was cancelled or is only a draft is not a row: there is nothing left to wait for. Nothing clears a queue when its
            // class is cancelled, so the class is judged here (review of #8177).
            if (slotsById[place.SlotId] is not { } slot || !IsStillWorthWaitingFor(slot, now))
                continue;

            if (!tenantNames.TryGetValue(place.TenantId, out var tenantName))
            {
                tenantName = (await tenants.FindAsync(new TenantId(place.TenantId), cancellationToken).ConfigureAwait(false))?.Name ?? string.Empty;
                tenantNames[place.TenantId] = tenantName;
            }

            var instructor = slot.InstructorId is { } instructorId && instructorMap.TryGetValue(instructorId, out var found) ? found : null;
            result.Add(new StudentQueuedEntryDto(
                place.EntryId, place.TenantId, tenantName, place.SlotId, slot.Title,
                slot.ScheduledRange.StartUtc, slot.ScheduledRange.EndUtc, place.Place, instructor?.DisplayName ?? string.Empty));
        }

        return [.. result.OrderBy(e => e.StartUtc)];
    }

    public async Task<bool> LeaveAsync(PlatformActorId actorId, Guid entryId, CancellationToken cancellationToken)
    {
        var own = await GetQueuedAsync(actorId, cancellationToken).ConfigureAwait(false);
        if (own.FirstOrDefault(e => e.EntryId == entryId) is not { } entry)
            return false;

        await using var scope = _scopeFactory.CreateAsyncScope();
        try
        {
            await scope.ServiceProvider.GetRequiredService<LeaveWaitlistHandler>()
                .HandleAsync(new LeaveWaitlistCommand(new TenantId(entry.TenantId), new WaitlistEntryId(entryId)), cancellationToken)
                .ConfigureAwait(false);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    // A queue stands for a class that exists, is on offer and is still ahead: not cancelled, not a draft, not begun. (A PAUSED class stays: the host stopped it by hand and may resume it.)
    internal static bool IsStillWorthWaitingFor(Modules.Scheduling.Domain.Entities.ScheduleSlot slot, DateTimeOffset now) =>
        slot.Status is not (Modules.Scheduling.Domain.Entities.ScheduleSlotStatus.Cancelled or Modules.Scheduling.Domain.Entities.ScheduleSlotStatus.Draft)
        && slot.TimeRange is { } range && range.StartUtc > now;
}
