// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.CRM;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Student;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Booking;

// A row of the «Бронювання» cell (#2536): a booking with the client NAMED and the class it is for
// resolved. Booking owns a ClientId and a SlotId and neither a name nor a class title — CRM and Scheduling
// do — so the reads are composed in the Web layer (#1904).
// #5700 — ClassEndUtc is the class's actual end, not derived from ClassStartUtc: canon §6c places the
// past-mark boundary at the END (a class in progress is still the most present thing in the feed), and a
// row whose slot was deleted must say so by leaving this null rather than inventing an end from the request
// time — the booking row it fed (retired with the «Бронювання» cell, D52-E14).
// #6294 — ClientId is null for a venue-less booking (its subject is a platform actor, carried in
// ClientActorId), and TenantId names the studio the booking belongs to — null for a venue-less one. The
// Host facet's rows all share the caller's tenant; the Teacher facet's span studios, so the row carries it.
public sealed record TenantBookingView(
    Guid BookingId,
    Guid? ClientId,
    Guid SlotId,
    string? ClientDisplayName,
    string? ClassTitle,
    DateTimeOffset? ClassStartUtc,
    string Status,
    DateTimeOffset RequestedAtUtc,
    DateTimeOffset? ClassEndUtc = null,
    // #5698 — the client's platform actor, when linked, so the Web layer can resolve their face
    // (IPersonAvatarClient.GetManyAsync). Null for an unregistered/walk-in client, same as ClientDto's own.
    Guid? ClientActorId = null,
    Guid? TenantId = null,
    // #6314 — what the detail sheet needs to answer "what is it for, who made it, what happened to it":
    // the booking's own timeline, the slot's hall/instructor/price, and the CRM client (contact + the id
    // ClientDetail opens by). Client is null for a venue-less booking, whose subject is not a CRM client.
    DateTimeOffset? ConfirmedAtUtc = null,
    DateTimeOffset? CancelledAtUtc = null,
    string? CancellationReasonCode = null,
    string? HallName = null,
    string? InstructorDisplayName = null,
    long? PriceKopecks = null,
    FlowOS.Modules.CRM.Application.Queries.ClientDto? Client = null);

// #6311 — what the class sheet needs to decide whether a venue-less row offers «Скасувати».
public readonly record struct VenuelessCancelEligibility(bool IsSlotOwner, TimeSpan CancellationWindow);

public interface IBookingAdminClient
{
    // The «Бронювання» cell's window (#2536): every booking of the studio's classes STARTING in [from, to],
    // any status, with the client and the class named. #6294 — windowed on the class time, not the request
    // time: the row already sits at the class time, and the Teacher facet can only window that way (owner
    // ruling on #6294 Q3: the two facets are consistent).
    Task<IReadOnlyList<TenantBookingView>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    // #6294 — the Teacher facet's «Бронювання»: every booking of the classes the teacher OWNS (venue-less,
    // hoteling) or LEADS inside a studio, starting in [from, to], any status. Never the studio's whole book.
    Task<IReadOnlyList<TenantBookingView>> GetForTeacherInWindowAsync(PlatformActorId teacherActorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    // Cancel a booking, asking the caller ONLY for the reason (#2536).
    //
    // The retired /admin/bookings form collected classStartUtc and cancellationWindowHours as fields the
    // OPERATOR typed — the very two values Booking.Cancel checks its deadline against
    // (classStartUtc - cancellationWindow). Supplying both sides of an invariant to the person it
    // constrains is not a gate: type a class-start far enough ahead, or a window of zero, and the check
    // always passes.
    //
    // Neither value is the operator's to give: the class start is a FACT OF THE SLOT (the system knows it),
    // and the window is a STUDIO POLICY. So this resolves the start from Scheduling and reads the window
    // from the studio's own tenant setting (#5621 — ITenantStatusQuery.GetCancellationWindowHoursAsync),
    // the same setting the Telegram path reads, rather than a literal repeated per caller.
    // #3082 — the overload that TOOK `classStartUtc` and `cancellationWindow` from its caller is gone, not
    // deprecated. It had no production caller left (only test stubs throwing NotSupportedException), and
    // leaving an unsafe shape available is how the HTTP endpoint came to use it in the first place: the
    // safe path above was written for the admin form and the dangerous one stayed reachable beside it.
    Task<BookingDto> CancelBookingWithReasonAsync(TenantId tenantId, Guid bookingId, string reasonCode, CancellationToken cancellationToken);

    // #4344/#5621 — the window this client passes to CancelBookingCommand, exposed so the class sheet can
    // withhold the key when Booking.Cancel would refuse it, by asking this value rather than re-typing a
    // literal. That the AGGREGATE owns the deadline (#2536, above) is why the operator no longer TYPES
    // it — it was never a reason for the sheet to offer the key regardless of it. Now the studio's own
    // setting (#5621), not a shared constant, so it is asked per tenant rather than read as a property.
    Task<TimeSpan> GetCancellationWindowAsync(TenantId tenantId, CancellationToken cancellationToken);

    // #6311 — a venue-less booking has no studio, so neither the cancel nor its window can be asked of a
    // tenant. The authority is the OWNER of the booking's slot (SlotOwner.Practitioner), and the window is
    // that teacher's own setting (PractitionerProfile.CancellationWindowHours).
    // Eligibility is the sheet's read: is this viewer the slot's owner, and what is their window.
    // A slot that does not exist, has a studio, or belongs to someone else all answer IsSlotOwner = false —
    // the sheet withholds the key, and CancelVenuelessBookingAsync below refuses the same cases on its own.
    Task<VenuelessCancelEligibility> GetVenuelessCancelEligibilityAsync(PlatformActorId actorId, Guid slotId, CancellationToken cancellationToken);
    Task CancelVenuelessBookingAsync(PlatformActorId actorId, Guid bookingId, Guid slotId, string reasonCode, CancellationToken cancellationToken);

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

        // #3067/#4343 — resolved server-side, and a slot we cannot find is refused rather than assumed
        // future/open.
        var slotFacts = await sp.GetRequiredService<SlotStartLookup>()
            .FindBookingFactsAsync(tenantId, slotId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("booking.slot_not_found");

        // #11767, DEC-276 — the people of a class a teacher owns are the teacher's data: the tenant that only holds the hall has no
        // studio-client door to it, so for this door the slot is not the tenant's to book. Until the actor route takes the class
        // (#11776: the flag, or a confidential class) it is booked as before.
        if (slotFacts.IsClosedToTheStudio(sp.GetRequiredService<IReleaseFlagGate>()))
            throw new InvalidOperationException("booking.slot_not_found");

        // #3006 — the rule holds when a STUDIO books the seat, not only when the teacher books it
        // themselves. An operator booking the teacher into their own class produces the same impossible
        // roster, and this path never sees a PlatformActorId, so the client is resolved to one first.
        var bookerIsSlotInstructor = await sp.GetRequiredService<SlotInstructorBookerCheck>()
            .ForClientAsync(tenantId, clientId, slotId, cancellationToken).ConfigureAwait(false);

        // #3096 — null means pay-per-class, not a failure.
        // #5569 — this door does not charge, by design: a host records a booking for a client whose money
        // question is settled off-screen. Door register: FlowOS.Web.Payments.BookingPaymentFlow.
        var membershipId = await sp.GetRequiredService<UsableMembershipLookup>()
            .FindForAsync(tenantId, clientId, slotId, cancellationToken).ConfigureAwait(false);

        // #12059 (owner 03.12) — a newcomer the host adds gets the first-class price, as on every self-service door: the order is written
        // from these facts, and a host who takes the first-class amount at the desk must not leave the difference owed.
        var trial = await sp.GetRequiredService<TrialEligibilityLookup>()
            .ResolveAsync(tenantId, clientId, slotId, slotFacts.Discipline, slotFacts.PriceKopecks, slotFacts.EventType, cancellationToken).ConfigureAwait(false);

        return await sp.GetRequiredService<CreateBookingHandler>().HandleAsync(
            new CreateBookingCommand(tenantId, new ClientId(clientId), new SlotId(slotId), slotCapacity, TenantSuspended: false,
                BookerIsSlotInstructor: bookerIsSlotInstructor, SlotStartUtc: slotFacts.StartUtc,
                SlotStatusIsBookingOpen: slotFacts.IsBookingOpen, MembershipId: membershipId,
                TrialRequested: trial.TrialApplies, SlotIsRegularClass: TrialEligibilityLookup.IsRegularClass(slotFacts.EventType),
                HasPriorConfirmedBookingInDiscipline: trial.HasPriorInDiscipline, TrialIsDiscounted: trial.IsDiscounted,
                SlotFormat: slotFacts.Format, AttendanceMode: AttendanceModeDefaults.For(slotFacts.Format))
            { Author = BookingAuthor.Host },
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

        var slots = await sp.GetRequiredService<GetTenantSlotsInWindowQueryHandler>()
            .HandleAsync(new GetTenantSlotsInWindowQuery(tenantId, from, to), cancellationToken)
            .ConfigureAwait(false);

        // #7480 — the studio sees a number for a practitioner's class in its rented hall, never the people: the bookings
        // held by a PlatformActor are the practitioner's to read (GetForTeacherInWindowAsync), not this tenant window's.
        return await ComposeAsync(sp, slots, includeActorBookings: false, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<TenantBookingView>> GetForTeacherInWindowAsync(
        PlatformActorId teacherActorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var slots = await sp.GetRequiredService<GetTeacherSlotsInWindowQueryHandler>()
            .HandleAsync(new GetTeacherSlotsInWindowQuery(teacherActorId, from, to), cancellationToken)
            .ConfigureAwait(false);

        return await ComposeAsync(sp, slots, includeActorBookings: true, cancellationToken).ConfigureAwait(false);
    }

    // The slots are already the viewer's scope (the studio's, or the teacher's own), so the bookings are
    // read by slot id across tenants — GetBookingsForSlotsQuery. Names come from where each subject lives:
    // a Client-subject booking is a CRM client of its OWN studio (one CRM read per studio, never per row),
    // a venue-less booking's subject is a platform actor named by their profile (#5017's rule).
    private static async Task<IReadOnlyList<TenantBookingView>> ComposeAsync(
        IServiceProvider sp, IReadOnlyList<ScheduleSlotDto> slots, bool includeActorBookings, CancellationToken cancellationToken)
    {
        if (slots.Count == 0) return [];

        var bookings = await sp.GetRequiredService<GetBookingsForSlotsQueryHandler>()
            .HandleAsync(new GetBookingsForSlotsQuery([.. slots.Select(s => s.Id)]), cancellationToken)
            .ConfigureAwait(false);
        if (!includeActorBookings)
            bookings = [.. bookings.Where(b => b.SubjectKind == BookingSubjectKind.Client)];

        if (bookings.Count == 0) return [];

        var clients = new Dictionary<Guid, FlowOS.Modules.CRM.Application.Queries.ClientDto>();
        var crm = sp.GetRequiredService<FlowOS.Modules.CRM.Application.Queries.GetClientsByIdsQueryHandler>();
        foreach (var studio in bookings.Where(b => b.SubjectKind == BookingSubjectKind.Client).GroupBy(b => b.TenantId!.Value))
        {
            var studioClients = await crm
                .HandleAsync(new FlowOS.Modules.CRM.Application.Queries.GetClientsByIdsQuery(
                    new TenantId(studio.Key), [.. studio.Select(b => b.SubjectId).Distinct()]), cancellationToken)
                .ConfigureAwait(false);
            foreach (var c in studioClients)
                clients[c.Id] = c;
        }

        // Halls are tenant-scoped: one read per studio in the window, never per row (FeedSlotMapper's shape).
        var hallNames = new Dictionary<Guid, string>();
        var halls = sp.GetRequiredService<IHallRepository>();
        foreach (var studio in slots.Where(s => s.HallId.HasValue && s.TenantId.HasValue).Select(s => s.TenantId!.Value).Distinct())
        {
            foreach (var hall in await halls.GetByTenantAsync(new TenantId(studio), cancellationToken).ConfigureAwait(false))
                hallNames[hall.Id.Value] = hall.Name;
        }

        var actorNames = new Dictionary<Guid, string?>();
        var students = sp.GetRequiredService<IStudentClient>();
        var practitioners = sp.GetRequiredService<IPractitionerClient>();
        foreach (var actorId in bookings.Where(b => b.SubjectKind == BookingSubjectKind.PlatformActor).Select(b => b.SubjectId).Distinct())
        {
            var (name, _) = await LinkedClientIdentityResolver
                .ResolveAsync(students, practitioners, user: null, new PlatformActorId(actorId), cancellationToken)
                .ConfigureAwait(false);
            actorNames[actorId] = string.IsNullOrWhiteSpace(name) ? null : name;
        }

        var slotsById = slots.ToDictionary(s => s.Id);

        return bookings
            .Select(b =>
            {
                slotsById.TryGetValue(b.SlotId, out var slot);
                var isClient = b.SubjectKind == BookingSubjectKind.Client;
                var client = isClient ? clients.GetValueOrDefault(b.SubjectId) : null;
                return new TenantBookingView(
                    b.Id,
                    isClient ? b.SubjectId : null,
                    b.SlotId,
                    isClient ? (client is null ? null : $"{client.FirstName} {client.LastName}".Trim()) : actorNames.GetValueOrDefault(b.SubjectId),
                    slot?.Title,
                    slot?.StartUtc,
                    b.Status, b.RequestedAtUtc,
                    slot?.EndUtc,
                    isClient ? client?.LinkedActorId : b.SubjectId,
                    b.TenantId,
                    b.ConfirmedAtUtc,
                    b.CancelledAtUtc,
                    b.CancellationReasonCode,
                    slot?.HallId is { } hallId ? hallNames.GetValueOrDefault(hallId) : null,
                    string.IsNullOrWhiteSpace(slot?.InstructorDisplayName) ? null : slot.InstructorDisplayName,
                    slot?.PriceKopecks,
                    client);
            })
            .ToList();
    }

    // #5621 — the studio's own cancellation-window setting, replacing the 24h constant the Telegram path
    // used to share with this client (one repeated literal, not a studio setting, was the OPEN QUESTION
    // #2536 recorded rather than multiplied).
    public async Task<TimeSpan> GetCancellationWindowAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var hours = await scope.ServiceProvider.GetRequiredService<ITenantStatusQuery>()
            .GetCancellationWindowHoursAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return TimeSpan.FromHours(hours);
    }

    public async Task<VenuelessCancelEligibility> GetVenuelessCancelEligibilityAsync(
        PlatformActorId actorId, Guid slotId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var owner = await FindVenuelessSlotOwnerAsync(sp, slotId, cancellationToken).ConfigureAwait(false);
        if (owner is not { } ownerId || ownerId != actorId)
            return new VenuelessCancelEligibility(false, TimeSpan.Zero);

        return new VenuelessCancelEligibility(true, await WindowOfAsync(sp, actorId, cancellationToken).ConfigureAwait(false));
    }

    public async Task CancelVenuelessBookingAsync(
        PlatformActorId actorId, Guid bookingId, Guid slotId, string reasonCode, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        // The class start is a FACT OF THE SLOT, and the owner is too — both are resolved here, never taken
        // from the caller. A slot that has vanished cannot have its deadline computed and must not be
        // cancelled against on a guessed one (the studio path's rule, CancelBookingWithReasonAsync).
        var slot = await sp.GetRequiredService<IScheduleSlotRepository>()
            .FindByIdAsync(new ScheduleSlotId(slotId), cancellationToken).ConfigureAwait(false);
        if (slot is null)
            throw new InvalidOperationException("booking.slot_not_found");

        var owner = slot.Owner.Kind == SlotOwnerKind.Practitioner ? PlatformActorId.From(slot.Owner.Id) : (PlatformActorId?)null;

        // The window is the OWNER's setting; a caller who is not the owner is refused by the aggregate, so
        // whose window it is only matters on the path that will succeed.
        var window = await WindowOfAsync(sp, actorId, cancellationToken).ConfigureAwait(false);

        await sp.GetRequiredService<CancelVenuelessBookingHandler>().HandleAsync(
            new CancelVenuelessBookingCommand(
                actorId, new BookingId(bookingId), new SlotId(slotId), owner, slot.ScheduledRange.StartUtc, window, reasonCode, AllowAfterWindowWithoutRefund: true),
            cancellationToken).ConfigureAwait(false);
    }

    private static async Task<PlatformActorId?> FindVenuelessSlotOwnerAsync(
        IServiceProvider sp, Guid slotId, CancellationToken cancellationToken)
    {
        var slot = await sp.GetRequiredService<IScheduleSlotRepository>()
            .FindByIdAsync(new ScheduleSlotId(slotId), cancellationToken).ConfigureAwait(false);
        return slot is not null && slot.Owner.Kind == SlotOwnerKind.Practitioner
            ? PlatformActorId.From(slot.Owner.Id)
            : null;
    }

    private static async Task<TimeSpan> WindowOfAsync(IServiceProvider sp, PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var profile = await sp.GetRequiredService<GetOwnPractitionerProfileHandler>()
            .HandleAsync(new GetOwnPractitionerProfileQuery(actorId), cancellationToken).ConfigureAwait(false);
        return TimeSpan.FromHours(profile?.CancellationWindowHours ?? PractitionerProfile.DefaultCancellationWindowHours);
    }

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

        var cancellationWindowHours = await sp.GetRequiredService<ITenantStatusQuery>()
            .GetCancellationWindowHoursAsync(tenantId, cancellationToken).ConfigureAwait(false);

        return await sp.GetRequiredService<CancelBookingHandler>().HandleAsync(
            new CancelBookingCommand(tenantId, new BookingId(bookingId), slot.StartUtc, TimeSpan.FromHours(cancellationWindowHours), reasonCode),
            cancellationToken).ConfigureAwait(false);
    }

}
