// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Queries;

/// <summary>
/// New bookings per week by the channel of their first touch (#9981, visibility baseline §9). Counts only: no booking,
/// person, tenant or slot appears in the answer, so it can be shown to an operator without carrying personal data.
/// <paramref name="Tenant"/> null is the platform-wide read (the operator's); a tenant id narrows it to that studio's own
/// bookings, which is the shape a studio would be offered and the one the isolation test pins.
/// </summary>
public sealed record GetFirstTouchBookingCountsQuery(DateTimeOffset FromUtc, DateTimeOffset ToUtc, TenantId? Tenant = null)
{
    /// <summary>
    /// When set, the read is narrowed to the bookings of THESE classes (#9982, D52-V2a: a teacher's own, wherever they are held) and <see cref="Tenant"/> is ignored. An empty set is a valid answer: no classes, no bookings.
    /// </summary>
    public IReadOnlyCollection<SlotId>? Slots { get; init; }
}

/// <summary>One week (the Monday, UTC, that starts it) and how many bookings were requested in it, per channel.</summary>
public sealed record FirstTouchWeek(DateOnly WeekStart, IReadOnlyDictionary<AttributionChannel, int> Bookings)
{
    public int Total => Bookings.Values.Sum();
}

/// <summary>A booking's request time and its stored attribution — the only two columns the read takes from the table.</summary>
public sealed record BookingAttributionRow(DateTimeOffset RequestedAtUtc, AttributionInfo? Attribution);

public sealed class GetFirstTouchBookingCountsQueryHandler
{
    private readonly IBookingRepository _repository;

    public GetFirstTouchBookingCountsQueryHandler(IBookingRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<FirstTouchWeek>> HandleAsync(GetFirstTouchBookingCountsQuery query, CancellationToken cancellationToken)
    {
        var rows = query.Slots is { } slots
            ? await _repository.GetAttributionRowsForSlotsAsync(slots, query.FromUtc, query.ToUtc, cancellationToken).ConfigureAwait(false)
            : await _repository.GetAttributionRowsAsync(query.Tenant, query.FromUtc, query.ToUtc, cancellationToken).ConfigureAwait(false);

        return rows
            .GroupBy(r => WeekStart(r.RequestedAtUtc))
            .OrderBy(g => g.Key)
            .Select(g => new FirstTouchWeek(
                g.Key,
                Enum.GetValues<AttributionChannel>().ToDictionary(
                    channel => channel,
                    channel => g.Count(r => AttributionChannelClassifier.Classify(r.Attribution) == channel))))
            .ToList();
    }

    // The Monday of the week the instant falls in, in UTC: a fixed bucket, so the same booking is never counted in two weeks.
    private static DateOnly WeekStart(DateTimeOffset at)
    {
        var day = DateOnly.FromDateTime(at.UtcDateTime);
        var sinceMonday = ((int)day.DayOfWeek + 6) % 7;
        return day.AddDays(-sinceMonday);
    }
}
