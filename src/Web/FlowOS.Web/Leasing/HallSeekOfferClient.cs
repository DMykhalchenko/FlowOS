// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Web.Leasing;

// What the teacher reads of a host's offer (D52-X63b, #12320, board HallOfferSheet): the hall by name, the space and its place, the window on the host's own clock and its price.
public sealed record HallOfferDto(
    Guid OfferId, string HallName, string SpaceName, string? Place, HallSeekDays Days, TimeOnly Start, HallSeekDuration Duration,
    bool Weekly, DateOnly Until, int Seats, long PriceKopecks, IReadOnlyList<string>? Conditions = null);

// «Забронювати» / «Відхилити» of the teacher's side of one offer. ADR-0014: each operation resolves its handlers from a fresh child scope.
public interface IHallSeekOfferClient
{
    // Null when the offer is gone, not for this teacher, or already answered.
    Task<HallOfferDto?> GetAsync(PlatformActorId teacher, Guid offerId, CancellationToken cancellationToken);

    // The number of rentals confirmed. All or none: a window of the series that is taken fails the whole booking with a HallSeekWindowTakenException that names its date.
    Task<int> BookAsync(PlatformActorId teacher, Guid offerId, CancellationToken cancellationToken);

    Task DeclineAsync(PlatformActorId teacher, Guid offerId, CancellationToken cancellationToken);
}

public sealed class HallSeekOfferClient(IServiceScopeFactory scopeFactory, TimeProvider clock, ILogger<HallSeekOfferClient> logger) : IHallSeekOfferClient
{
    // «Умови» of the board: the place's own amenities as the class sheet's strip reads them (the owner's top ones first); a place that declared nothing has no row.
    private const int ConditionLimit = 3;

    public async Task<HallOfferDto?> GetAsync(PlatformActorId teacher, Guid offerId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var offer = await sp.GetRequiredService<IHallSeekOfferRepository>().FindForTeacherAsync(teacher, HallSeekOfferId.From(offerId), cancellationToken).ConfigureAwait(false);
        if (offer is not { Status: HallSeekOfferStatus.Offered })
            return null;

        var studio = await sp.GetRequiredService<ITenantRepository>().FindAsync(offer.TenantId, cancellationToken).ConfigureAwait(false);
        var halls = await sp.GetRequiredService<IHallRepository>().GetByTenantAsync(offer.TenantId, cancellationToken).ConfigureAwait(false);
        var hall = halls.FirstOrDefault(h => h.Id.Value == offer.HallId);
        if (studio is null || hall is null)
            return null;

        return new HallOfferDto(
            offer.Id.Value, hall.Name, studio.Name, studio.AddressLocality, offer.Days, offer.StartTime, offer.Duration,
            offer.UntilDate > offer.FirstDate, offer.UntilDate, hall.Capacity, offer.QuotedKopecks, await ConditionsAsync(sp, offer.TenantId, cancellationToken).ConfigureAwait(false));
    }

    private async Task<IReadOnlyList<string>> ConditionsAsync(IServiceProvider sp, FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, CancellationToken cancellationToken)
    {
        try
        {
            var conditions = await sp.GetRequiredService<FlowOS.Modules.Platform.Application.Places.GetPlaceConditionsHandler>().HandleAsync(
                new FlowOS.Modules.Platform.Application.Places.GetPlaceConditionsQuery(tenantId, System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName),
                cancellationToken).ConfigureAwait(false);
            return [.. conditions.Badges.Take(ConditionLimit).Select(b => b.Name)];
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Reading the place conditions of tenant {TenantId} for a hall offer failed; the row is omitted.", tenantId);
            return [];
        }
    }

    public async Task<int> BookAsync(PlatformActorId teacher, Guid offerId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var offer = await sp.GetRequiredService<IHallSeekOfferRepository>().FindForTeacherAsync(teacher, HallSeekOfferId.From(offerId), cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.HallSeekOffer.NotOffered);
        var studio = await sp.GetRequiredService<ITenantRepository>().FindAsync(offer.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.HallSeekOffer.NotOffered);

        int rentals;
        try
        {
            rentals = await sp.GetRequiredService<BookHallSeekOfferHandler>()
                .HandleAsync(new BookHallSeekOfferCommand(teacher, offerId, studio.TimeZoneId), cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Two answers at once (the host closed it, or the request was booked through another offer): the second one finds it no longer offered.
            throw new InvalidOperationException(DomainErrorCodes.HallSeekOffer.NotOffered);
        }

        await CloseRowAsync(sp, teacher, offerId, asDone: true, cancellationToken).ConfigureAwait(false);
        return rentals;
    }

    public async Task DeclineAsync(PlatformActorId teacher, Guid offerId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        try
        {
            await sp.GetRequiredService<DeclineHallSeekOfferHandler>()
                .HandleAsync(new DeclineHallSeekOfferCommand(teacher, offerId), cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new InvalidOperationException(DomainErrorCodes.HallSeekOffer.NotOffered);
        }

        await CloseRowAsync(sp, teacher, offerId, asDone: false, cancellationToken).ConfigureAwait(false);
    }

    // The person's own answer closes their row now, not when the outbox gets to the event.
    // The answer is already committed here: a failure to close the row is logged and left to the outbox handler, which closes it anyway — it must not read as an answer that was not saved.
    private async Task CloseRowAsync(IServiceProvider sp, PlatformActorId teacher, Guid offerId, bool asDone, CancellationToken cancellationToken)
    {
        try
        {
            await sp.GetRequiredService<ResolveActionItemsHandler>().HandleAsync(
                new ResolveActionItemsCommand(
                    ActionItemType.HallSeekOffer, ActionItemSubjectKind.HallSeekOffer, offerId, clock.GetUtcNow(),
                    RecipientRef: ActionItemRecipient.From(RecipientRef.ForActor(teacher.Value)).Value, AsExpired: !asDone, ClosedBy: ActionItemClosedBy.Person),
                cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Closing the row of the hall offer {Offer} after its answer failed; the outbox closes it.", offerId);
        }
    }
}
