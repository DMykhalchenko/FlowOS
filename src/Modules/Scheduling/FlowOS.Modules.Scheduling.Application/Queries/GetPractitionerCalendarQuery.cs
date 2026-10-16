// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;

namespace FlowOS.Modules.Scheduling.Application.Queries;

public sealed record GetPractitionerCalendarQuery(
    IReadOnlyList<TenantId> TenantIds,
    DateTimeOffset From,
    DateTimeOffset To);

public sealed class GetPractitionerCalendarHandler
{
    private readonly IScheduleSlotRepository _repository;

    public GetPractitionerCalendarHandler(IScheduleSlotRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<PractitionerCalendarDayDto>> HandleAsync(
        GetPractitionerCalendarQuery query,
        CancellationToken cancellationToken)
    {
        if (query.TenantIds.Count == 0)
            return [];

        var slots = await _repository
            .GetBookingOpenByTenantIdsAndDateRangeAsync(query.TenantIds, query.From, query.To, cancellationToken)
            .ConfigureAwait(false);

        return slots
            .GroupBy(s => s.ScheduledRange.StartUtc.Date)
            .OrderBy(g => g.Key)
            .Select(g => new PractitionerCalendarDayDto(
                DateOnly.FromDateTime(g.Key),
                g.Select(PractitionerCalendarSlotDto.From).ToList()))
            .ToList();
    }
}

public sealed record PractitionerCalendarDayDto(DateOnly Date, IReadOnlyList<PractitionerCalendarSlotDto> Slots);

public sealed record PractitionerCalendarSlotDto(
    Guid Id,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Capacity,
    string Status,
    // #4952 — nullable: a venue-less slot has no studio tenant.
    Guid? StudioTenantId,
    // Scheduling has no reference to Booking, so this stays 0 here and is filled in by the Web-layer
    // caller (PractitionerScheduleClient) via a batch count, same pattern as DefaultActiveFeedStore's
    // feed enrichment (#3191) — reported live: a booked class kept showing full availability (#5018).
    int BookedCount = 0)
{
    public static PractitionerCalendarSlotDto From(ScheduleSlot slot) => new(
        slot.Id.Value,
        slot.Title,
        slot.ScheduledRange.StartUtc,
        slot.ScheduledRange.EndUtc,
        slot.Capacity ?? 0,
        slot.Status.ToString(),
        slot.TenantId?.Value);
}
