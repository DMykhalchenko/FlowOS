// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Web.Booking;
using FlowOS.Web.CRM;
using FlowOS.Web.Payments;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using ClientOrigin = FlowOS.Modules.CRM.Domain.ValueObjects.ClientOrigin;

namespace FlowOS.Web.Telegram;

internal sealed class TelegramBookingAdapter : ITelegramBookingPort
{
    private readonly CreateBookingHandler _createBooking;
    private readonly CancelBookingHandler _cancelBooking;
    private readonly GetClientBookingsQueryHandler _getClientBookings;
    private readonly IBookingRepository _bookingRepository;
    private readonly IScheduleSlotRepository _slotRepository;
    private readonly IClientRepository _clients;
    private readonly ResolveOrCreateLinkedClientHandler _resolveClient;
    private readonly IsActorSlotInstructorHandler _isSlotInstructor;
    private readonly UserManager<FlowOSUser> _users;
    private readonly IStudentClient _students;
    private readonly IPractitionerClient _practitioners;
    private readonly FlowOS.Web.Booking.UsableMembershipLookup _usableMembership;
    private readonly ITenantStatusQuery _tenantStatus;
    private readonly SelfServiceBookingCheckout _checkout;
    private readonly IConfiguration _configuration;
    private readonly FlowOS.Web.Booking.ActorSlotBooker _actorBooker;
    private readonly FlowOS.Web.Booking.TrialEligibilityLookup _trials;
    private readonly IWaitlistRepository _waitlist;
    private readonly AcceptWaitlistPromotionHandler _acceptPromotion;
    private readonly TimeProvider _clock;

    public TelegramBookingAdapter(
        CreateBookingHandler createBooking,
        CancelBookingHandler cancelBooking,
        GetClientBookingsQueryHandler getClientBookings,
        IBookingRepository bookingRepository,
        IScheduleSlotRepository slotRepository,
        IClientRepository clients,
        ResolveOrCreateLinkedClientHandler resolveClient,
        IsActorSlotInstructorHandler isSlotInstructor,
        UserManager<FlowOSUser> users,
        IStudentClient students,
        IPractitionerClient practitioners,
        FlowOS.Web.Booking.UsableMembershipLookup usableMembership,
        ITenantStatusQuery tenantStatus,
        SelfServiceBookingCheckout checkout,
        IConfiguration configuration,
        FlowOS.Web.Booking.ActorSlotBooker actorBooker,
        FlowOS.Web.Booking.TrialEligibilityLookup trials,
        IWaitlistRepository waitlist,
        AcceptWaitlistPromotionHandler acceptPromotion,
        TimeProvider clock)
    {
        _waitlist = waitlist;
        _acceptPromotion = acceptPromotion;
        _clock = clock;
        _actorBooker = actorBooker;
        _trials = trials;
        _createBooking = createBooking;
        _cancelBooking = cancelBooking;
        _getClientBookings = getClientBookings;
        _bookingRepository = bookingRepository;
        _slotRepository = slotRepository;
        _clients = clients;
        _resolveClient = resolveClient;
        _isSlotInstructor = isSlotInstructor;
        _users = users;
        _students = students;
        _practitioners = practitioners;
        _usableMembership = usableMembership;
        _tenantStatus = tenantStatus;
        _checkout = checkout;
        _configuration = configuration;
    }

    public async Task<TelegramBookingResult> RequestBookingAsync(
        TenantId tenantId, PlatformActorId actorId, Guid slotId, CancellationToken cancellationToken)
    {
        var slot = await _slotRepository.FindAsync(new ScheduleSlotId(slotId), tenantId, cancellationToken);
        if (slot is null)
            return new TelegramBookingResult(TelegramBookingOutcome.NotFound);

        // #2805 — the same rule the web booking path enforces: a slot is bookable only while it is open AND
        // has not yet started. This path checked only slot-existence, so it accepted a draft, cancelled, or
        // already-started class. A non-bookable slot is unavailable, same as a missing one → NotFound.
        if (!slot.IsBookableAt(DateTimeOffset.UtcNow))
            return new TelegramBookingResult(TelegramBookingOutcome.NotFound);

        // #7480 — a practitioner's class in this studio's hall is booked by the practitioner's route: no CRM client in this studio, and the
        // studio's launch gate, membership and checkout are not the booker's to meet for a class the studio does not own.
        if (_actorBooker.CanBook(slot))
        {
            var instructor = await _isSlotInstructor
                .HandleAsync(new IsActorSlotInstructorQuery(slot.Id, actorId), cancellationToken)
                .ConfigureAwait(false);
            try
            {
                var actorBooking = await _actorBooker.BookAsync(slot, actorId, BookingAuthor.Person, instructor, cancellationToken).ConfigureAwait(false);
                return new TelegramBookingResult(TelegramBookingOutcome.Confirmed, actorBooking.Id, null);
            }
            catch (InvalidOperationException ex) when (ex.Message == "booking.class_is_full")
            {
                return new TelegramBookingResult(TelegramBookingOutcome.ClassFull);
            }
            catch (InvalidOperationException ex) when (ex.Message == "booking.already_booked")
            {
                return new TelegramBookingResult(TelegramBookingOutcome.AlreadyBooked);
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                return new TelegramBookingResult(TelegramBookingOutcome.Refused);
            }
        }

        // #3745 — the launch gate: the bot is a booking path exactly like the storefront's own, and
        // reaches CreateBookingCommand independently of it. Refused before any CRM client is minted.
        var bookingOpen = await _tenantStatus
            .IsBookingOpenAsync(tenantId, DateTimeOffset.UtcNow, cancellationToken).ConfigureAwait(false);
        if (!bookingOpen)
            return new TelegramBookingResult(TelegramBookingOutcome.Refused);

        // Resolve-or-CREATE, the same three-step the web booking path takes (EventDetailClient, DEC-032).
        //
        // Not a nicety: anyone may now connect Telegram, not only a studio's existing customers (#2671).
        // A teacher who connects the bot and taps «book» has no CRM client in this studio yet — and if we
        // merely looked one up, the bot would answer «account not linked», a dead end this change would
        // itself have created. Booking through the bot is booking; it mints the client just as the web does.
        var bookerIsSlotInstructor = await _isSlotInstructor
            .HandleAsync(new IsActorSlotInstructorQuery(slot.Id, actorId), cancellationToken)
            .ConfigureAwait(false);

        var client = await ResolveOrCreateClientAsync(tenantId, actorId, cancellationToken).ConfigureAwait(false);
        if (client is null)
            return new TelegramBookingResult(TelegramBookingOutcome.NotFound);

        // #3096 — null means pay-per-class, not a failure. Whether the booking then owes an online payment
        // is asked after it commits (#6336, below).
        var membershipId = await _usableMembership
            .FindForAsync(tenantId, client.Value, slotId, cancellationToken).ConfigureAwait(false);

        // #12059 — a newcomer is booked at the first-class price, as on the web doors: the order is written from the booking's trial
        // facts, and the checkout link handed back below charges the order.
        var eventType = slot.EventType.ToString();
        var trial = await _trials
            .ResolveAsync(tenantId, client.Value, slotId, slot.Discipline, slot.PriceKopecks, eventType, cancellationToken).ConfigureAwait(false);

        try
        {
            var dto = await _createBooking.HandleAsync(
                // #3006 — the bot is an entry point like any other, and the teacher it books for is the
                // same person the web path refuses. #2671 made this reachable: anyone may connect the bot,
                // so a teacher tapping «book» on their own class arrives exactly here.
                new CreateBookingCommand(tenantId, new ClientId(client.Value), new SlotId(slotId), slot.Capacity ?? 0, TenantSuspended: false,
                    BookerIsSlotInstructor: bookerIsSlotInstructor, SlotStartUtc: slot.ScheduledRange.StartUtc,
                    // #4343 — this path already refuses via IsBookableAt above (status half included); the
                    // aggregate guard is a second lock on a door this caller had bolted, same as #3067.
                    SlotStatusIsBookingOpen: slot.Status == ScheduleSlotStatus.BookingOpen,
                    SlotIsConfidential: slot.IsConfidential,
                    BookedThrough: FlowOS.Modules.Booking.Domain.ValueObjects.BookedThrough.App,
                    MembershipId: membershipId,
                    TrialRequested: trial.TrialApplies,
                    SlotIsRegularClass: FlowOS.Web.Booking.TrialEligibilityLookup.IsRegularClass(eventType),
                    HasPriorConfirmedBookingInDiscipline: trial.HasPriorInDiscipline,
                    TrialIsDiscounted: trial.IsDiscounted,
                    SlotFormat: slot.Format, AttendanceMode: FlowOS.Web.Booking.AttendanceModeDefaults.For(slot.Format))
                { Author = BookingAuthor.Person },
                cancellationToken);
            // #6336 — this door CHARGES now: the studio's payment-timing policy is honoured by handing the
            // checkout link back with the confirmation (see the door register in BookingPaymentFlow.cs).
            var payment = await OfferCheckoutAsync(tenantId, slotId, dto.Id, actorId, cancellationToken).ConfigureAwait(false);
            return new TelegramBookingResult(TelegramBookingOutcome.Confirmed, dto.Id, payment);
        }
        catch (InvalidOperationException ex) when (ex.Message == "booking.class_is_full")
        {
            return new TelegramBookingResult(TelegramBookingOutcome.ClassFull);
        }
        catch (InvalidOperationException ex) when (ex.Message == "booking.already_booked")
        {
            return new TelegramBookingResult(TelegramBookingOutcome.AlreadyBooked);
        }
        // #2708 — any other refusal Booking can raise. Retrying a rejection does not turn it into a yes,
        // and an escape here lands in a webhook Telegram redelivers indefinitely.
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return new TelegramBookingResult(TelegramBookingOutcome.Refused);
        }
    }

    public async Task<TelegramBookingResult> CancelBookingAsync(
        TenantId tenantId, PlatformActorId actorId, Guid bookingId, CancellationToken cancellationToken)
    {
        var booking = await _bookingRepository.FindAsync(new BookingId(bookingId), tenantId, cancellationToken);
        // #12635 — someone else's booking answers exactly like a missing one, so the reply does not confirm that an id exists.
        if (booking is null || !await IsOwnBookingAsync(tenantId, actorId, booking, cancellationToken))
            return new TelegramBookingResult(TelegramBookingOutcome.NotFound);

        var slot = await _slotRepository.FindAsync(new ScheduleSlotId(booking.SlotId.Value), tenantId, cancellationToken);
        var classStartUtc = slot?.ScheduledRange.StartUtc ?? DateTimeOffset.UtcNow;

        // #5621 — the studio's own policy, not a literal repeated per caller.
        var cancellationWindowHours = await _tenantStatus.GetCancellationWindowHoursAsync(tenantId, cancellationToken);

        try
        {
            var cancelled = await _cancelBooking.HandleAsync(
                new CancelBookingCommand(tenantId, new BookingId(bookingId), classStartUtc, TimeSpan.FromHours(cancellationWindowHours), "client_request", AllowAfterWindowWithoutRefund: true),
                cancellationToken);
            return new TelegramBookingResult(
                !cancelled.CancelledWithoutRefund ? TelegramBookingOutcome.Cancelled
                    // D52-X70: the late move is the reason even when the window has passed too — the same order as the class sheet.
                    : booking.MovedAfterCancellationDeadline ? TelegramBookingOutcome.CancelledMovedLate
                    : TelegramBookingOutcome.CancelledWithoutRefund);
        }
        // DEC-274 item 2 (#7474): the window no longer refuses; what is left on time is a class that has begun.
        catch (InvalidOperationException ex) when (ex.Message == "booking.class_already_started")
        {
            return new TelegramBookingResult(TelegramBookingOutcome.ClassStarted);
        }
        // #2708 — any other refusal Booking can raise. Retrying a rejection does not turn it into a yes,
        // and an escape here lands in a webhook Telegram redelivers indefinitely.
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return new TelegramBookingResult(TelegramBookingOutcome.Refused);
        }
    }

    public async Task<TelegramBookingResult> AcceptPromotionAsync(
        TenantId tenantId, PlatformActorId actorId, Guid entryId, CancellationToken cancellationToken)
    {
        var entry = await _waitlist.FindAsync(new WaitlistEntryId(entryId), tenantId, cancellationToken);
        // Someone else's entry answers exactly like a missing one, as the cancel does (#12635).
        if (entry is null || !await IsOwnSubjectAsync(tenantId, actorId, entry.SubjectKind, entry.SubjectId, cancellationToken))
            return new TelegramBookingResult(TelegramBookingOutcome.NotFound);

        try
        {
            await _acceptPromotion.HandleAsync(new AcceptWaitlistPromotionCommand(tenantId, entry.Id, _clock.GetUtcNow()), cancellationToken);
            return new TelegramBookingResult(TelegramBookingOutcome.PromotionAccepted);
        }
        // The offer ran out, or the entry is no longer an offer (answered already, or returned to the queue): nothing was taken.
        catch (InvalidOperationException ex) when (ex.Message is "booking.promotion_expired" or "booking.invalid_waitlist_transition")
        {
            return new TelegramBookingResult(TelegramBookingOutcome.PromotionGone);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return new TelegramBookingResult(TelegramBookingOutcome.Refused);
        }
    }

    // The bound person's own booking: one keyed by them directly, or one of their linked client in this studio (the same client GetUpcomingBookingsAsync lists).
    private async Task<bool> IsOwnBookingAsync(TenantId tenantId, PlatformActorId actorId, FlowOS.Modules.Booking.Domain.Entities.Booking booking, CancellationToken cancellationToken)
        => await IsOwnSubjectAsync(tenantId, actorId, booking.SubjectKind, booking.SubjectId, cancellationToken);

    private async Task<bool> IsOwnSubjectAsync(TenantId tenantId, PlatformActorId actorId, BookingSubjectKind kind, Guid subjectId, CancellationToken cancellationToken)
    {
        if (kind == BookingSubjectKind.PlatformActor)
            return subjectId == actorId.Value;

        var linked = await _clients.FindByLinkedActorAsync(tenantId, actorId, cancellationToken).ConfigureAwait(false);
        return linked is not null && !linked.IsErased && linked.Id.Value == subjectId;
    }

    public async Task<IReadOnlyList<TelegramBookingDto>> GetUpcomingBookingsAsync(
        TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken)
    {
        // A READ, so it never creates: someone with no client in this studio has booked nothing here, and
        // that is an empty list, not an error.
        var linked = await _clients.FindByLinkedActorAsync(tenantId, actorId, cancellationToken).ConfigureAwait(false);
        if (linked is null || linked.IsErased)
            return [];

        var result = await _getClientBookings.HandleAsync(
            new GetClientBookingsQuery(tenantId, new ClientId(linked.Id.Value), new PageRequest(0, 20)),
            cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var upcoming = result.Items
            .Where(b => b.Status != "Cancelled")
            .ToList();

        // Enrich with slot titles via slot repository; on miss, use slot ID as fallback
        var enriched = new List<TelegramBookingDto>(upcoming.Count);
        foreach (var b in upcoming)
        {
            var slot = await _slotRepository.FindAsync(new ScheduleSlotId(b.SlotId), tenantId, cancellationToken);
            if (slot is not null && slot.ScheduledRange.StartUtc < now)
                continue;

            enriched.Add(new TelegramBookingDto(
                b.Id,
                slot?.Title ?? b.SlotId.ToString(),
                slot?.ScheduledRange.StartUtc ?? DateTimeOffset.MinValue,
                b.Status));
        }

        return enriched;
    }

    // The bot answers a webhook, so there is no request origin that is the product's own: the checkout's
    // callback and return URLs come from the same configured public origin the email letters use.
    // Whitespace-guarded for the same reason EmailLetterComposer is (an empty compose default is "", not null).
    private async Task<TelegramBookingPayment?> OfferCheckoutAsync(
        TenantId tenantId, Guid slotId, Guid bookingId, PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var baseUrl = FlowOS.Web.Presentation.PublicOrigin.Configured(_configuration);
        if (baseUrl is null)
            return null;

        var offer = await _checkout.OfferAsync(
            tenantId.Value, slotId, bookingId, actorId, baseUrl, returnUrl: $"{baseUrl}/me/event/{slotId}",
            cancellationToken).ConfigureAwait(false);
        return offer is null ? null : new TelegramBookingPayment(offer.CheckoutUrl, offer.Required);
    }

    // Null only when the account is missing. DEC-133 (#5894) — an account with no email books too: the CRM
    // client is created with the phone instead (this used to return null and refuse the booking).
    // Internal for TelegramBookingAdapterClientTests (#12192): the bot must not hand the CRM an unconfirmed address.
    internal async Task<Guid?> ResolveOrCreateClientAsync(
        TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var existing = await _clients.FindByLinkedActorAsync(tenantId, actorId, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
            return existing.Id.Value;

        var user = await _users.FindByIdAsync(actorId.Value.ToString()).ConfigureAwait(false);
        if (user is null)
            return null;

        // #5017 — name a brand-new client from the actor's own profile, never from the sign-in key. #12190 — the command is built as on every
        // other booking path: a CONFIRMED e-mail only (#11606), and with no e-mail the account's phone key (DEC-133, #5894).
        var (displayName, _) = await LinkedClientIdentityResolver.ResolveAsync(
            _students, _practitioners, user, actorId, cancellationToken).ConfigureAwait(false);

        var created = await _resolveClient
            .HandleAsync(LinkedClientCommandLookup.Build(tenantId, actorId, user, displayName, ClientOrigin.Booking), cancellationToken)
            .ConfigureAwait(false);

        return created.Value;
    }
}
