// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Booking;
using FlowOS.Web.Payments;
using FlowOS.Web.Student;
using FlowOS.Web.Telegram;

namespace FlowOS.Web.Scheduling;

// #13836 — a class the person has not booked, for a caller that is not a page (the first-party API). It asks what EventDetail asks and walks the rules of its dock (RefreshDock, PayTimings);
// each client opens its own scope per call (ADR-0014). The refusals are the booking's own: this only says beforehand what it would answer.
internal sealed class OpenClassClient(
    IEventDetailClient events, IEventAccessClient access, IFamilyBookingClient families, IBookingContactClient contacts, ITelegramConnectClient telegram,
    ClassSeriesDates series, TimeProvider clock, ILogger<OpenClassClient> logger) : IOpenClassClient
{
    public async Task<OpenClassDto?> GetAsync(PlatformActorId actor, Guid slotId, CancellationToken cancellationToken)
    {
        if (await events.GetAsync(slotId, cancellationToken).ConfigureAwait(false) is not { Status: not "Draft" } model)
            return null;

        var (action, queued, offer) = await ActionAsync(actor, model, cancellationToken).ConfigureAwait(false);
        var facts = new OpenClassDto(
            model.SlotId, model.Title, model.StartUtc, model.EndUtc, action,
            IsCancelled: model.Status == "Cancelled",
            OpensAtUtc: model.IsBookingOpen ? null : model.BookingOpensAtUtc,
            model.StudioName, model.HallName,
            model.IsOnline ? null : BookedClassFacts.AddressOf(model), model.IsOnline ? null : BookedClassFacts.RoutableAddressOf(model),
            model.IsOnline, model.IsHybrid, model.ConditionBadges, model.IsOnline ? null : model.ShelterMinutes, model.Description,
            string.IsNullOrWhiteSpace(model.InstructorDisplayName) ? null : model.InstructorDisplayName,
            model.Disciplines, model.IsIndividual, model.Capacity, model.IsHybrid ? model.HallBooked : model.Booked, model.PriceKopecks,
            FreeCancelUntilUtc: model.CancellationWindow > TimeSpan.Zero ? model.StartUtc - model.CancellationWindow : null,
            Offer: offer is null ? null : new OpenClassOffer(offer.EntryId, offer.ExpiresAtUtc),
            MeetingProvider: model.IsHybrid ? model.MeetingProvider : null,
            SeriesDates: await series.ReadAsync(slotId, booked: false, cancellationToken).ConfigureAwait(false));

        // What a place costs is also said to a person who waits for one, and to one who is offered one.
        if (queued is not null)
            return await WithQueueAsync(await WithPaymentAsync(facts, actor, queued.TenantId, cancellationToken).ConfigureAwait(false), actor, queued, cancellationToken).ConfigureAwait(false);
        if (offer is not null)
            return await WithPaymentAsync(facts, actor, offer.TenantId, cancellationToken).ConfigureAwait(false);

        if (action != OpenClassAction.Book)
            return facts;

        // A teacher with no space takes the money at the place (board EventBook).
        facts = model.TenantId is { } space
            ? await WithPaymentAsync(facts, actor, space, cancellationToken).ConfigureAwait(false)
            : facts with { Payment = model.PriceKopecks is > 0 ? OpenClassPayment.AtThePlace : OpenClassPayment.None };
        var phone = await PhoneAsync(actor, model, cancellationToken).ConfigureAwait(false);
        return phone.Show ? facts with { PhoneSeenBySpace = phone.SpaceName, PhoneSeenByTeacher = phone.TeacherName } : facts;
    }

    private async Task<(OpenClassAction Action, StudentQueuedEntryDto? Queued, StudentSeatOfferDto? Offer)> ActionAsync(PlatformActorId actor, EventDetailViewModel model, CancellationToken cancellationToken)
    {
        if (model.Status == "Cancelled" || model.StartUtc <= clock.GetUtcNow()
            || model.InstructorActorId == actor.Value || model.OwnerActorId == actor.Value || model.RentedOwnerActorId == actor.Value)
            return Plain(OpenClassAction.None);

        // The class of an independent teacher has no queue and asks nothing more (#14071).
        if (model.TenantId is null)
            return Plain(model.IsFull || !model.IsBookingOpen ? OpenClassAction.None : OpenClassAction.Book);

        // Someone who runs the space is its host there, with the host's own keys.
        if ((await access.GetAsync(actor, model.SlotId, cancellationToken).ConfigureAwait(false)).Roles.HasFlag(PersonOccurrenceRoles.OwnSpace))
            return Plain(OpenClassAction.None);

        // An offer holds no seat (#7353): with the class full again there is nothing to take.
        if (model is { IsHallFull: false, IsBookingOpen: true } && await events.GetMyOfferAsync(model.SlotId, actor, cancellationToken).ConfigureAwait(false) is { } offer)
            return (OpenClassAction.TakeSeat, null, offer);

        if (await events.GetMyQueueEntryAsync(model.SlotId, actor, cancellationToken).ConfigureAwait(false) is { } queued)
            return (OpenClassAction.Waiting, queued, null);

        if (!model.IsBookingOpen)
            return Plain(OpenClassAction.None);

        if (model.IsFull)
            return Plain(model.IsIndividual ? OpenClassAction.None : OpenClassAction.Queue);

        return Plain(await families.GetAsync(model.SlotId, actor, cancellationToken).ConfigureAwait(false) is not null
            ? OpenClassAction.BookOnWeb
            : OpenClassAction.Book);

        static (OpenClassAction, StudentQueuedEntryDto?, StudentSeatOfferDto?) Plain(OpenClassAction action) => (action, null, null);
    }

    private async Task<OpenClassDto> WithQueueAsync(OpenClassDto facts, PlatformActorId actor, StudentQueuedEntryDto queued, CancellationToken cancellationToken)
    {
        var left = facts.Payment == OpenClassPayment.Membership
            ? await events.GetMembershipVisitsLeftAfterAsync(queued.TenantId, facts.SlotId, actor, cancellationToken).ConfigureAwait(false)
            : null;
        var connected = false;
        try
        {
            connected = (await telegram.GetAsync(queued.TenantId, actor.Value, cancellationToken).ConfigureAwait(false)).IsConnected;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A line of the sheet, not the sheet.
            logger.LogWarning(ex, "Whether Telegram is connected could not be read for class {SlotId}.", facts.SlotId);
        }

        return facts with { Queue = new OpenClassQueue(queued.EntryId, queued.Place, connected, left) };
    }

    private async Task<OpenClassDto> WithPaymentAsync(OpenClassDto facts, PlatformActorId actor, Guid space, CancellationToken cancellationToken)
    {
        var membership = await events.HasUsableMembershipAsync(space, facts.SlotId, actor, cancellationToken).ConfigureAwait(false);
        if (facts.PriceKopecks is not > 0)
            return facts with { Payment = membership ? OpenClassPayment.Membership : OpenClassPayment.None };

        var trial = await events.GetTrialEligibilityAsync(facts.SlotId, actor, cancellationToken).ConfigureAwait(false);
        facts = facts with { FirstPriceKopecks = !trial.TrialApplies ? null : trial.IsDiscounted ? trial.DiscountedPriceKopecks : 0 };
        if (membership)
            return facts with { Payment = OpenClassPayment.Membership };

        facts = facts with
        {
            MembershipNotCovering = await events.HoldsNonCoveringMembershipAsync(space, facts.SlotId, actor, cancellationToken).ConfigureAwait(false),
            Coupon = trial.TrialApplies ? null : await events.GetCouponOfferAsync(facts.SlotId, actor, cancellationToken).ConfigureAwait(false),
        };
        if (trial is { TrialApplies: true, IsDiscounted: false })
            return facts with { Payment = OpenClassPayment.FirstFree };

        return facts with
        {
            Payment = await events.GetBookingPayFlowAsync(facts.SlotId, cancellationToken).ConfigureAwait(false) switch
            {
                BookingPayFlow.OnlineRequired => OpenClassPayment.Online,
                BookingPayFlow.Choice => OpenClassPayment.OnlineOrAtThePlace,
                _ => OpenClassPayment.AtThePlace,
            },
        };
    }

    // A line of the sheet, not the sheet: a read that fails leaves it out, as on the web.
    private async Task<BookingContactLine> PhoneAsync(PlatformActorId actor, EventDetailViewModel model, CancellationToken cancellationToken)
    {
        try
        {
            return await contacts.GetAsync(actor, model.StudioName, model.InstructorDisplayName, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Who will see the phone for class {SlotId} could not be read.", model.SlotId);
            return BookingContactLine.None;
        }
    }
}
