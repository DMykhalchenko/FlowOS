using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Commands;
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
    string InstructorDisplayName,
    int Capacity,
    int Booked,
    string Status)
{
    public int Remaining => Math.Max(0, Capacity - Booked);
    public bool IsFull => Capacity > 0 && Booked >= Capacity;
}

// How the student chose to settle (T1b). Booking is created regardless — presence constitutes the act;
// payment is separate (T2). FromMembership draws a visit; PayNow/PayAfter defer the money.
public enum BookingPayTiming { FromMembership, PayNow, PayAfter }

public enum RegisterOutcome { Booked, Waitlisted, NotFound, Failed }

public interface IEventDetailClient
{
    Task<EventDetailViewModel?> GetAsync(Guid slotId, CancellationToken cancellationToken);
    Task<RegisterOutcome> RegisterAsync(Guid slotId, PlatformActorId actor, string email, BookingPayTiming timing, CancellationToken cancellationToken);
    Task<RegisterOutcome> JoinWaitlistAsync(Guid slotId, PlatformActorId actor, string email, CancellationToken cancellationToken);
}

public sealed class EventDetailClient : IEventDetailClient
{
    private readonly GetEventDetailHandler _detail;
    private readonly IBookingRepository _bookings;
    private readonly ITenantRepository _tenants;
    private readonly ResolveOrCreateLinkedClientHandler _resolveClient;
    private readonly CreateBookingHandler _createBooking;
    private readonly JoinWaitlistHandler _joinWaitlist;

    public EventDetailClient(
        GetEventDetailHandler detail,
        IBookingRepository bookings,
        ITenantRepository tenants,
        ResolveOrCreateLinkedClientHandler resolveClient,
        CreateBookingHandler createBooking,
        JoinWaitlistHandler joinWaitlist)
    {
        _detail = detail;
        _bookings = bookings;
        _tenants = tenants;
        _resolveClient = resolveClient;
        _createBooking = createBooking;
        _joinWaitlist = joinWaitlist;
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
            tenant?.Name ?? string.Empty, detail.InstructorDisplayName, detail.Capacity, booked, detail.Status);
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

        try
        {
            // Booking ≠ payment: the booking is created regardless of pay-timing (presence = the act).
            await _createBooking.HandleAsync(
                new CreateBookingCommand(tenantId, new ClientId(crmClientId.Value), new SlotId(slotId), detail.Capacity, TenantSuspended: false),
                cancellationToken).ConfigureAwait(false);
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
                new JoinWaitlistCommand(tenantId, new ClientId(crmClientId.Value), new SlotId(slotId), detail.Capacity),
                cancellationToken).ConfigureAwait(false);
            return RegisterOutcome.Waitlisted;
        }
        catch (InvalidOperationException)
        {
            return RegisterOutcome.Failed;
        }
    }
}
