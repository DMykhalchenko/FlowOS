// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Booking;
using FlowOS.Web.Relationships;

namespace FlowOS.Web.Feed;

public interface IWaiterHintClient
{
    /// <summary>The hint for the class of the person that has just ended, or null when there is nothing to offer.</summary>
    Task<WaiterHint?> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    /// <summary>Whether the offered date can still be booked: the hint may have stood on the screen for an hour.</summary>
    Task<bool> IsStillOpenAsync(WaiterHint hint, CancellationToken cancellationToken);
}

// ADR-0014: a fresh DI child scope per call; it runs beside the feed's own loader.
internal sealed class WaiterHintClient(IServiceScopeFactory scopeFactory, ISeriesDatesClient seriesDates, TimeProvider clock) : IWaiterHintClient
{
    public async Task<WaiterHint?> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;

        var hidden = await services.GetRequiredService<GetHiddenBannersHandler>().HandleAsync(new GetHiddenBannersQuery(actorId), cancellationToken).ConfigureAwait(false);
        if (WaiterHintPolicy.IsResting(hidden, now))
            return null;

        // The feed's own window: a class that began this far back is still «today» to the person.
        var past = await services.GetRequiredService<StudentCommitmentFeedSource>().GetAsync(actorId, now - FeedWindowPolicy.ActualInProgressLookback, now).ConfigureAwait(false);
        // «Сховати» of «Наступне заняття» closed the offer for this class (D52-X108).
        if (WaiterHintPolicy.Ended(past, now) is not { } ended || hidden.Any(h => h.Kind == HiddenBannerKind.NextClass && h.SlotId == ended.SlotId))
            return null;

        var upcoming = await services.GetRequiredService<IStudentBookingClient>().GetUpcomingBookingsAsync(actorId, cancellationToken).ConfigureAwait(false);
        var booked = upcoming.Where(b => b.StartUtc > now && b.SlotId != ended.SlotId).Select(b => b.SlotId).Distinct().ToList();
        var offers = await services.GetRequiredService<ISlotOfferReader>().GetAsync([ended.SlotId, .. booked], cancellationToken).ConfigureAwait(false);
        var series = offers.FirstOrDefault(o => o.SlotId == ended.SlotId);

        // A later date of the series already booked means the person is coming back: there is nothing to ask.
        if (series is null || series.Confidential || series.Offer == ended.SlotId || offers.Any(o => o.SlotId != ended.SlotId && o.Offer == series.Offer))
            return null;

        var next = (await seriesDates.GetAsync(ended.SlotId, cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        return next is null
            ? null
            : new WaiterHint(ended, next.SlotId, next.StartUtc,
                WaiterHintPolicy.Tone(services.GetRequiredService<IDisciplineTaxonomyReader>(), ended.DisciplineKey, ended.SecondDisciplineKey));
    }

    public async Task<bool> IsStillOpenAsync(WaiterHint hint, CancellationToken cancellationToken) =>
        (await seriesDates.GetAsync(hint.Ended.SlotId, cancellationToken).ConfigureAwait(false)).Any(d => d.SlotId == hint.OfferSlotId);
}
