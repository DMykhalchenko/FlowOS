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
    bool Weekly, DateOnly Until, int Seats, long PriceKopecks);

// «Забронювати» / «Відхилити» of the teacher's side of one offer. ADR-0014: each operation resolves its handlers from a fresh child scope.
public interface IHallSeekOfferClient
{
    // Null when the offer is gone, not for this teacher, or already answered.
    Task<HallOfferDto?> GetAsync(PlatformActorId teacher, Guid offerId, CancellationToken cancellationToken);

    // The number of rentals confirmed. All or none: a window of the series that is taken fails the whole booking with a HallSeekWindowTakenException that names its date.
    Task<int> BookAsync(PlatformActorId teacher, Guid offerId, CancellationToken cancellationToken);

    Task DeclineAsync(PlatformActorId teacher, Guid offerId, CancellationToken cancellationToken);
}

public sealed class HallSeekOfferClient(IServiceScopeFactory scopeFactory, TimeProvider clock) : IHallSeekOfferClient
{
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
            offer.UntilDate > offer.FirstDate, offer.UntilDate, hall.Capacity, offer.QuotedKopecks);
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
    private async Task CloseRowAsync(IServiceProvider sp, PlatformActorId teacher, Guid offerId, bool asDone, CancellationToken cancellationToken) =>
        await sp.GetRequiredService<ResolveActionItemsHandler>().HandleAsync(
            new ResolveActionItemsCommand(
                ActionItemType.HallSeekOffer, ActionItemSubjectKind.HallSeekOffer, offerId, clock.GetUtcNow(),
                RecipientRef: ActionItemRecipient.From(RecipientRef.ForActor(teacher.Value)).Value, AsExpired: !asDone, ClosedBy: ActionItemClosedBy.Person),
            cancellationToken).ConfigureAwait(false);
}
