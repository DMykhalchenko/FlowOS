using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Scheduling;

// The view model for the event-detail surface (T1a): scheduling-owned slot detail (GetEventDetail,
// #1647) stitched with the studio name and the Booking-owned confirmed count.
public sealed record EventDetailViewModel(
    Guid SlotId,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string StudioName,
    Guid TenantId,
    string InstructorDisplayName,
    Guid? InstructorActorId,
    int Capacity,
    int Booked,
    string Status,
    string? HallName,
    // The slot's price in kopecks (#2245): null = no price row, 0 = «Безкоштовно», >0 = UAH amount.
    long? PriceKopecks,
    // A longer class blurb (#2247); null = no description block.
    string? Description = null,
    // The class cover image URL (#2095); null = no image, the hero renders its empty state.
    string? CoverImageUrl = null)
{
    public int Remaining => Math.Max(0, Capacity - Booked);
    public bool IsFull => Capacity > 0 && Booked >= Capacity;
}

// How the student chose to settle (T1b). Booking is created regardless — presence constitutes the act;
// payment is separate (T2). FromMembership draws a visit; PayNow/PayAfter defer the money.
public enum BookingPayTiming { FromMembership, PayNow, PayAfter }

public enum RegisterOutcome { Booked, Waitlisted, NotFound, Failed }

public enum CancelOutcome { Cancelled, WindowClosed, Failed }

public interface IEventDetailClient
{
    Task<EventDetailViewModel?> GetAsync(Guid slotId, CancellationToken cancellationToken);
    Task<RegisterOutcome> RegisterAsync(Guid slotId, PlatformActorId actor, string email, BookingPayTiming timing, CancellationToken cancellationToken);
    Task<RegisterOutcome> JoinWaitlistAsync(Guid slotId, PlatformActorId actor, string email, CancellationToken cancellationToken);
    // The actor's active booking for this slot (read-only — does not create a CRM client), or null.
    Task<Guid?> GetMyBookingIdAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken);
    Task<CancelOutcome> CancelAsync(Guid slotId, Guid bookingId, string reasonCode, CancellationToken cancellationToken);
}

public sealed class EventDetailClient : IEventDetailClient
{
    private readonly GetEventDetailHandler _detail;
    private readonly IBookingRepository _bookings;
    private readonly ITenantRepository _tenants;
    private readonly ResolveOrCreateLinkedClientHandler _resolveClient;
    private readonly CreateBookingHandler _createBooking;
    private readonly JoinWaitlistHandler _joinWaitlist;
    private readonly IClientRepository _clients;
    private readonly CancelBookingHandler _cancelBooking;
    private readonly FlowOS.Web.Booking.UsableMembershipLookup _usableMembership;

    private static readonly TimeSpan CancellationWindow = TimeSpan.FromHours(24);

    public EventDetailClient(
        GetEventDetailHandler detail,
        IBookingRepository bookings,
        ITenantRepository tenants,
        ResolveOrCreateLinkedClientHandler resolveClient,
        CreateBookingHandler createBooking,
        JoinWaitlistHandler joinWaitlist,
        IClientRepository clients,
        CancelBookingHandler cancelBooking,
        FlowOS.Web.Booking.UsableMembershipLookup usableMembership)
    {
        _detail = detail;
        _bookings = bookings;
        _tenants = tenants;
        _resolveClient = resolveClient;
        _createBooking = createBooking;
        _joinWaitlist = joinWaitlist;
        _clients = clients;
        _cancelBooking = cancelBooking;
        _usableMembership = usableMembership;
    }

    public async Task<EventDetailViewModel?> GetAsync(Guid slotId, CancellationToken cancellationToken)
    {
        var detail = await _detail
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken)
            .ConfigureAwait(false);
        if (detail is null)
            return null;

        var tenantId = new TenantId(detail.TenantId);
        var booked = await _bookings
            .CountConfirmedForSlotAsync(tenantId, new SlotId(slotId), cancellationToken)
            .ConfigureAwait(false);
        var tenant = await _tenants.FindAsync(tenantId, cancellationToken).ConfigureAwait(false);

        return new EventDetailViewModel(
            detail.SlotId, detail.Title, detail.StartUtc, detail.EndUtc,
            tenant?.Name ?? string.Empty, detail.TenantId, detail.InstructorDisplayName, detail.InstructorActorId, detail.Capacity, booked, detail.Status, detail.HallName, detail.PriceKopecks, detail.Description, detail.CoverImageUrl);
    }

    public async Task<RegisterOutcome> RegisterAsync(
        Guid slotId, PlatformActorId actor, string email, BookingPayTiming timing, CancellationToken cancellationToken)
    {
        var detail = await _detail
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken)
            .ConfigureAwait(false);
        if (detail is null)
            return RegisterOutcome.NotFound;

        var tenantId = new TenantId(detail.TenantId);
        // DEC-032: booking the slot resolves/creates the CRM client linked to this actor (consent).
        var crmClientId = await _resolveClient
            .HandleAsync(new ResolveOrCreateLinkedClientCommand(tenantId, actor, email), cancellationToken)
            .ConfigureAwait(false);

        // #3096 — null means pay-per-class, not a failure.
        var membershipId = await _usableMembership
            .FindForAsync(tenantId, crmClientId.Value, cancellationToken).ConfigureAwait(false);

        try
        {
            // Booking ≠ payment: the booking is created regardless of pay-timing (presence = the act).
            await _createBooking.HandleAsync(
                // #3006 — actor-to-actor. InstructorActorId is null for an unassigned or unlinked
                // instructor (DEC-032), and null is nobody, so it refuses no one.
                new CreateBookingCommand(tenantId, new ClientId(crmClientId.Value), new SlotId(slotId), detail.Capacity, TenantSuspended: false,
                    BookerIsSlotInstructor: detail.InstructorActorId == actor.Value,
                    // #3067 — this path is where a past class was actually bookable: GetEventDetailQuery
                    // returns a slot on existence alone (no status, no time filter), and nothing between
                    // here and the aggregate consulted the clock. The booking was created AND confirmed.
                    SlotStartUtc: detail.StartUtc,
                    MembershipId: membershipId),
                cancellationToken).ConfigureAwait(false);

            // The booking.confirmed notification USED to be requested here, by hand, in a try/catch
            // that swallowed its own failure (#1965). It now rides the event: Booking.Create raises
            // BookingCreated, the outbox records it in this very transaction, and
            // BookingConfirmedNotificationHandler requests the notification off the log (ADR-0015,
            // #2550).
            //
            // That is not a tidier arrangement of the same thing — it changes what is true. The old
            // call could lose the notification silently: if the process died between the booking's
            // commit and this line, the student was booked and never told, and nothing anywhere
            // recorded that a message was owed. The event is committed WITH the booking, so the debt
            // now outlives the crash.
            return RegisterOutcome.Booked;
        }
        catch (InvalidOperationException)
        {
            return RegisterOutcome.Failed;
        }
    }

    public async Task<RegisterOutcome> JoinWaitlistAsync(
        Guid slotId, PlatformActorId actor, string email, CancellationToken cancellationToken)
    {
        var detail = await _detail
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken)
            .ConfigureAwait(false);
        if (detail is null)
            return RegisterOutcome.NotFound;

        var tenantId = new TenantId(detail.TenantId);
        var crmClientId = await _resolveClient
            .HandleAsync(new ResolveOrCreateLinkedClientCommand(tenantId, actor, email), cancellationToken)
            .ConfigureAwait(false);

        try
        {
            await _joinWaitlist.HandleAsync(
                new JoinWaitlistCommand(tenantId, new ClientId(crmClientId.Value), new SlotId(slotId), detail.Capacity, detail.StartUtc),
                cancellationToken).ConfigureAwait(false);
            return RegisterOutcome.Waitlisted;
        }
        catch (InvalidOperationException)
        {
            return RegisterOutcome.Failed;
        }
    }

    public async Task<Guid?> GetMyBookingIdAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        var detail = await _detail
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken)
            .ConfigureAwait(false);
        if (detail is null)
            return null;

        var tenantId = new TenantId(detail.TenantId);
        var client = await _clients.FindByLinkedActorAsync(tenantId, actor, cancellationToken).ConfigureAwait(false);
        if (client is null)
            return null;

        var bookings = await _bookings
            .GetByClientAsync(tenantId, new ClientId(client.Id.Value), 0, 200, cancellationToken)
            .ConfigureAwait(false);

        var active = bookings.FirstOrDefault(b => b.SlotId == new SlotId(slotId) && b.Status == BookingStatus.Confirmed);
        return active?.Id.Value;
    }

    public async Task<CancelOutcome> CancelAsync(Guid slotId, Guid bookingId, string reasonCode, CancellationToken cancellationToken)
    {
        var detail = await _detail
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken)
            .ConfigureAwait(false);
        if (detail is null)
            return CancelOutcome.Failed;

        try
        {
            await _cancelBooking.HandleAsync(
                new CancelBookingCommand(
                    new TenantId(detail.TenantId),
                    new BookingId(bookingId),
                    detail.StartUtc,
                    CancellationWindow,
                    reasonCode),
                cancellationToken).ConfigureAwait(false);
            return CancelOutcome.Cancelled;
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("window", StringComparison.OrdinalIgnoreCase))
        {
            return CancelOutcome.WindowClosed;
        }
        catch (InvalidOperationException)
        {
            return CancelOutcome.Failed;
        }
    }
}
