// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Booking;

// A row of the «Бронювання» cell (#2536): a booking with the client NAMED and the class it is for
// resolved. Booking owns a ClientId and a SlotId and neither a name nor a class title — CRM and Scheduling
// do — so the reads are composed in the Web layer (#1904).
public sealed record TenantBookingView(
    Guid BookingId,
    Guid ClientId,
    Guid SlotId,
    string? ClientDisplayName,
    string? ClassTitle,
    DateTimeOffset? ClassStartUtc,
    string Status,
    DateTimeOffset RequestedAtUtc);

public interface IBookingAdminClient
{
    // The «Бронювання» cell's window (#2536): every booking requested in [from, to], any status, with the
    // client and the class named.
    Task<IReadOnlyList<TenantBookingView>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    // Cancel a booking, asking the caller ONLY for the reason (#2536).
    //
    // The retired /admin/bookings form collected classStartUtc and cancellationWindowHours as fields the
    // OPERATOR typed — the very two values Booking.Cancel checks its deadline against
    // (classStartUtc - cancellationWindow). Supplying both sides of an invariant to the person it
    // constrains is not a gate: type a class-start far enough ahead, or a window of zero, and the check
    // always passes.
    //
    // Neither value is the operator's to give: the class start is a FACT OF THE SLOT (the system knows it),
    // and the window is a STUDIO POLICY. So this resolves the start from Scheduling and applies the same
    // 24h window the Telegram path already uses (TelegramBookingAdapter.DefaultCancellationWindow) rather
    // than inventing a third convention. That the window is a constant in two places, and not a studio
    // setting, is recorded as an open question — not multiplied here.
    // #3082 — the overload that TOOK `classStartUtc` and `cancellationWindow` from its caller is gone, not
    // deprecated. It had no production caller left (only test stubs throwing NotSupportedException), and
    // leaving an unsafe shape available is how the HTTP endpoint came to use it in the first place: the
    // safe path above was written for the admin form and the dangerous one stayed reachable beside it.
    Task<BookingDto> CancelBookingWithReasonAsync(TenantId tenantId, Guid bookingId, string reasonCode, CancellationToken cancellationToken);

    // #4344 — the window this client passes to CancelBookingCommand, exposed so BookingDetail can withhold
    // the key when Booking.Cancel would refuse it, by asking this value rather than re-typing 24h. That the
    // AGGREGATE owns the deadline (#2536, above) is why the operator no longer TYPES it — it was never a
    // reason for the sheet to offer the key regardless of it.
    TimeSpan CancellationWindow { get; }

    Task<PagedResult<BookingDto>> GetClientBookingsAsync(TenantId tenantId, Guid clientId, int page, int pageSize, CancellationToken cancellationToken);
    Task<BookingDto> CreateBookingAsync(TenantId tenantId, Guid clientId, Guid slotId, int slotCapacity, CancellationToken cancellationToken);
    Task<ClassAvailabilityDto?> GetSlotAvailabilityAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken);

    // #2278 — the confirmed roster for a slot, used to pre-populate ActOccurrence Pending parts at Open.
    Task<IReadOnlyList<BookingDto>> GetSlotBookingsAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken);
}

public sealed class BookingAdminClient : IBookingAdminClient
{
    // ADR-0014 (#2454/#3146): each operation resolves its handlers/repositories/lookups from a fresh DI
    // child scope instead of constructor-injecting them, so overlapping calls on the same Blazor circuit
    // never share (and race on) the one circuit-scoped DbContext — the #2453 hazard. Every method opens ONE
    // scope and resolves everything it needs from it, so a multi-read composition (CreateBooking's
    // instructor-check → slot-start → membership → create; GetInWindow's bookings → clients → slots) still
    // shares a single DbContext within the call.
    private readonly IServiceScopeFactory _scopeFactory;

    public BookingAdminClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<PagedResult<BookingDto>> GetClientBookingsAsync(
        TenantId tenantId, Guid clientId, int page, int pageSize, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetClientBookingsQueryHandler>().HandleAsync(
            new GetClientBookingsQuery(tenantId, new ClientId(clientId), PageRequest.Of(page, pageSize)),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<BookingDto> CreateBookingAsync(
        TenantId tenantId, Guid clientId, Guid slotId, int slotCapacity, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        // #3006 — the rule holds when a STUDIO books the seat, not only when the teacher books it
        // themselves. An operator booking the teacher into their own class produces the same impossible
        // roster, and this path never sees a PlatformActorId, so the client is resolved to one first.
        var bookerIsSlotInstructor = await sp.GetRequiredService<SlotInstructorBookerCheck>()
            .ForClientAsync(tenantId, clientId, slotId, cancellationToken).ConfigureAwait(false);

        // #3067/#4343 — resolved server-side, and a slot we cannot find is refused rather than assumed
        // future/open.
        var slotFacts = await sp.GetRequiredService<SlotStartLookup>()
            .FindBookingFactsAsync(tenantId, slotId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("booking.slot_not_found");

        // #3096 — null means pay-per-class, not a failure.
        // #5569 — this door does not charge, by design: a host records a booking for a client whose money
        // question is settled off-screen. Door register: FlowOS.Web.Payments.BookingPaymentFlow.
        var membershipId = await sp.GetRequiredService<UsableMembershipLookup>()
            .FindForAsync(tenantId, clientId, cancellationToken).ConfigureAwait(false);

        return await sp.GetRequiredService<CreateBookingHandler>().HandleAsync(
            new CreateBookingCommand(tenantId, new ClientId(clientId), new SlotId(slotId), slotCapacity, TenantSuspended: false,
                BookerIsSlotInstructor: bookerIsSlotInstructor, SlotStartUtc: slotFacts.StartUtc,
                SlotStatusIsBookingOpen: slotFacts.IsBookingOpen, MembershipId: membershipId),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<ClassAvailabilityDto?> GetSlotAvailabilityAsync(
        TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var bookingRepository = sp.GetRequiredService<IBookingRepository>();
        return await sp.GetRequiredService<GetClassAvailabilityQueryHandler>().HandleAsync(
            new GetClassAvailabilityQuery(tenantId, new ScheduleSlotId(slotId)),
            id => bookingRepository.CountConfirmedForSlotAsync(tenantId, new SlotId(id), cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<BookingDto>> GetSlotBookingsAsync(
        TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetSlotBookingsQueryHandler>()
            .HandleAsync(new GetSlotBookingsQuery(tenantId, new SlotId(slotId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<TenantBookingView>> GetInWindowAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var bookings = await sp.GetRequiredService<GetTenantBookingsInWindowQueryHandler>()
            .HandleAsync(new GetTenantBookingsInWindowQuery(tenantId, from, to), cancellationToken)
            .ConfigureAwait(false);

        if (bookings.Count == 0) return [];

        // One read per foreign module for the whole window — never one per row.
        var clients = await sp.GetRequiredService<FlowOS.Modules.CRM.Application.Queries.GetClientsByIdsQueryHandler>()
            .HandleAsync(new FlowOS.Modules.CRM.Application.Queries.GetClientsByIdsQuery(
                tenantId, [.. bookings.Select(b => b.ClientId).Distinct()]), cancellationToken)
            .ConfigureAwait(false);

        var slots = await sp.GetRequiredService<FlowOS.Modules.Scheduling.Application.Queries.GetSlotsByIdsQueryHandler>()
            .HandleAsync(new FlowOS.Modules.Scheduling.Application.Queries.GetSlotsByIdsQuery(
                tenantId, [.. bookings.Select(b => b.SlotId).Distinct()]), cancellationToken)
            .ConfigureAwait(false);

        var namesById = clients.ToDictionary(c => c.Id, c => $"{c.FirstName} {c.LastName}".Trim());
        var slotsById = slots.ToDictionary(s => s.Id);

        return bookings
            .Select(b =>
            {
                slotsById.TryGetValue(b.SlotId, out var slot);
                return new TenantBookingView(
                    b.Id, b.ClientId, b.SlotId,
                    namesById.GetValueOrDefault(b.ClientId),
                    slot?.Title,
                    slot?.StartUtc,
                    b.Status, b.RequestedAtUtc);
            })
            .ToList();
    }

    // The studio's cancellation window. The same 24h the Telegram path uses — one convention, not a third.
    // It belongs in studio settings; that it is a constant repeated in two places is an OPEN QUESTION
    // (#2536), recorded rather than multiplied.
    private static readonly TimeSpan DefaultCancellationWindow = TimeSpan.FromHours(24);

    public TimeSpan CancellationWindow => DefaultCancellationWindow;

    public async Task<BookingDto> CancelBookingWithReasonAsync(
        TenantId tenantId, Guid bookingId, string reasonCode, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var booking = await sp.GetRequiredService<IBookingRepository>()
            .FindAsync(new BookingId(bookingId), tenantId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException("booking.not_found");

        // The class start is a FACT OF THE SLOT — resolved, never typed. A booking whose slot has vanished
        // cannot have its deadline computed at all, and must not be cancelled on a guessed one.
        var slots = await sp.GetRequiredService<FlowOS.Modules.Scheduling.Application.Queries.GetSlotsByIdsQueryHandler>()
            .HandleAsync(new FlowOS.Modules.Scheduling.Application.Queries.GetSlotsByIdsQuery(
                tenantId, [booking.SlotId.Value]), cancellationToken)
            .ConfigureAwait(false);

        var slot = slots.FirstOrDefault()
            ?? throw new InvalidOperationException("booking.slot_not_found");

        return await sp.GetRequiredService<CancelBookingHandler>().HandleAsync(
            new CancelBookingCommand(tenantId, new BookingId(bookingId), slot.StartUtc, DefaultCancellationWindow, reasonCode),
            cancellationToken).ConfigureAwait(false);
    }

}
