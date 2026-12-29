// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Relationships;

namespace FlowOS.Web.Help;

// ADR-0014: a fresh DI child scope per call; the key asks beside the page's own loader.
internal sealed class HelpChoiceClient(IServiceScopeFactory scopeFactory, ISeriesDatesClient seriesDates, INextClassReader nextClass, TimeProvider clock) : IHelpChoiceClient
{
    public async Task<HelpChoice> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;

        var bookings = services.GetRequiredService<IStudentBookingClient>();
        var upcoming = (await bookings.GetUpcomingBookingsAsync(actorId, cancellationToken).ConfigureAwait(false)).Where(b => !b.SlotCancelled && b.StartUtc > now).ToList();
        var past = (await bookings.GetBookingHistoryAsync(actorId, cancellationToken).ConfigureAwait(false)).Where(b => b.Status == "Confirmed" && !b.SlotCancelled).ToList();
        var next = upcoming.MinBy(b => b.StartUtc);
        var last = past.Where(b => b.EndUtc <= now).MaxBy(b => b.EndUtc);

        // The face is for a person none of whose classes in sight is sensitive or unknown; a person with no classes has nothing to be careful about (board WaiterMenuNew).
        var taxonomy = services.GetRequiredService<IDisciplineTaxonomyReader>();
        var inSight = last is null ? upcoming : [.. upcoming, last];
        var playful = inSight.All(b => WaiterHintPolicy.Tone(taxonomy, b.Discipline, b.SecondDiscipline) == FlowWaiterTone.Playful);

        return new HelpChoice(
            last is null ? null : await AgainAsync(services, actorId, last, upcoming, cancellationToken).ConfigureAwait(false),
            next is null ? null : new HelpClass(next.SlotId, next.SlotTitle, next.StartUtc),
            upcoming.Count + past.Count > 0,
            playful);
    }

    private async Task<HelpClass?> AgainAsync(IServiceProvider services, PlatformActorId actorId, EnrichedBookingDto last, IReadOnlyList<EnrichedBookingDto> upcoming, CancellationToken cancellationToken)
    {
        // With nothing booked ahead the offer is the one «Актуальне» makes (D52-X108).
        if (upcoming.Count == 0 && await nextClass.GetAsync(actorId, cancellationToken).ConfigureAwait(false) is { } next)
            return new HelpClass(next.SlotId, next.Title, next.StartUtc);

        var offers = await services.GetRequiredService<ISlotOfferReader>()
            .GetAsync([last.SlotId, .. upcoming.Select(b => b.SlotId).Distinct()], cancellationToken).ConfigureAwait(false);
        var series = offers.FirstOrDefault(o => o.SlotId == last.SlotId);
        if (series is null || series.Confidential || series.Offer == last.SlotId || offers.Any(o => o.SlotId != last.SlotId && o.Offer == series.Offer))
            return null;

        var date = (await seriesDates.GetAsync(last.SlotId, cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        return date is null ? null : new HelpClass(date.SlotId, last.SlotTitle, date.StartUtc);
    }
}
