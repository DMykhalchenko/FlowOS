// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Relationships;

/// <summary>One date of a series somebody can still book; <see cref="FreePlaces"/> is null for a class with no capacity limit.</summary>
public sealed record SeriesDateRow(Guid SlotId, DateTimeOffset StartUtc, DateTimeOffset EndUtc, int? FreePlaces);

// «Усі дати ›» of a class of a series (boards DetailSeries, DetailSeriesDates, D52-X63q item 7, #12147): the dates of the same series
// that are listed, not confidential and still have a place. A single class has no series, so it answers an empty list.
public interface ISeriesDatesClient
{
    Task<IReadOnlyList<SeriesDateRow>> GetAsync(Guid slotId, CancellationToken cancellationToken);
}

// ADR-0014: a fresh DI child scope per call, so two calls on one circuit never share its DbContext.
internal sealed class SeriesDatesClient(IServiceScopeFactory scopeFactory, TimeProvider clock) : ISeriesDatesClient
{
    // A series is read as far ahead as a class is published; the dates sheet shows the nearest and counts the rest.
    internal const int WindowDays = 180;

    public async Task<IReadOnlyList<SeriesDateRow>> GetAsync(Guid slotId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var offer = (await scope.ServiceProvider.GetRequiredService<ISlotOfferReader>().GetAsync([slotId], cancellationToken).ConfigureAwait(false))
            .FirstOrDefault();
        if (offer is null || offer.Offer == slotId)
            return [];

        var now = clock.GetUtcNow();
        var dates = (await scope.ServiceProvider.GetRequiredService<GetPublicOpenSlotsHandler>()
                .HandleAsync(new GetPublicOpenSlotsQuery(now, now.AddDays(WindowDays), HideLevel: HidingLevels.Catalogue), cancellationToken)
                .ConfigureAwait(false))
            .Where(s => s.RecurrenceGroupId == offer.Offer && !s.Confidential)
            .OrderBy(s => s.StartUtc)
            .ToList();
        if (dates.Count == 0)
            return [];

        var confirmed = await scope.ServiceProvider.GetRequiredService<IBookingRepository>()
            .CountConfirmedForSlotsAsync([.. dates.Select(s => new SlotId(s.SlotId))], cancellationToken).ConfigureAwait(false);

        return [.. dates
            .Select(s => new SeriesDateRow(s.SlotId, s.StartUtc, s.EndUtc, s.Capacity > 0 ? s.Capacity - confirmed.GetValueOrDefault(new SlotId(s.SlotId)) : null))
            .Where(r => r.FreePlaces is null or > 0)];
    }
}
