// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.CRM;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Web.Attendance;

/// <summary>
/// #7328 / DEC-211 item 6 — «Прийшла без запису»: one action by the conductor that makes a person's booking, marks them present
/// and, when asked, takes their money on the spot. «A payment is always bound to a booking» stays, so the payment is on the
/// BOOKING's order (see <see cref="WalkInBookingMatch"/>), never a part-keyed second one.
/// </summary>
public interface IWalkInAdmissionClient
{
    Task<WalkInAdmissionResult> AdmitAsync(WalkInAdmission admission, PlatformActorId conductor, CancellationToken cancellationToken);
}

/// <param name="SlotId">The class the person came to.</param>
/// <param name="ClientId">An existing CRM client of this studio, or null to create one from the name.</param>
/// <param name="FirstName">Required with no <paramref name="ClientId"/>.</param>
/// <param name="LastName">Required with no <paramref name="ClientId"/>.</param>
/// <param name="CashKopecks">Money taken at the desk with the admission; null or 0 admits without taking any.</param>
public sealed record WalkInAdmission(Guid SlotId, Guid? ClientId, string? FirstName, string? LastName, long? CashKopecks = null);

/// <param name="Payment">What the on-the-spot payment came to; null when none was asked for. A refused payment does NOT undo the admission.</param>
public sealed record WalkInAdmissionResult(
    bool IsSuccess, Guid? BookingId = null, Guid? ClientId = null, Guid? WalkInPartId = null, string? DisplayName = null,
    WalkInPaymentState? Payment = null, string? ErrorCode = null)
{
    public static WalkInAdmissionResult Failed(string code) => new(false, ErrorCode: code);
}

// Four modules (CRM, Booking, Attendance, Payments) and no single transaction across them — each has its own DbContext. The
// guarantee the DoD asks for is kept by ORDER and by COMPENSATION: nothing is written before the checks that can refuse cheaply;
// the booking is made before the presence mark; a refused presence mark withdraws the booking (a window-free cancel that answers
// only for a fresh walk-in booking, Booking.CancelBecauseWalkInAdmissionFailed); and money is taken LAST, so a payment can never
// exist without its booking and a failed payment leaves a booked, present person with an unpaid mark rather than a rollback.
// Each operation resolves its handlers from a fresh DI child scope — ADR-0014 / #2453.
public sealed class WalkInAdmissionClient : IWalkInAdmissionClient
{
    public const string RollbackFailed = "walk_in.rollback_failed";
    public const string NameRequired = "walk_in.name_required";
    public const string ClientNotFound = "walk_in.client_not_found";
    public const string NotOpen = "act.occurrence_not_open";
    public const string AccountRequired = "walk_in.account_required";
    public const string PaymentFailed = "walk_in.payment_failed";

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IAttendanceAdminClient _attendance;
    private readonly IBookingAdminClient _bookings;
    private readonly ICrmAdminClient _crm;
    private readonly IWalkInPaymentClient _payments;
    private readonly ILogger<WalkInAdmissionClient> _logger;

    public WalkInAdmissionClient(
        IServiceScopeFactory scopeFactory,
        IAttendanceAdminClient attendance,
        IBookingAdminClient bookings,
        ICrmAdminClient crm,
        IWalkInPaymentClient payments,
        ILogger<WalkInAdmissionClient> logger)
    {
        _scopeFactory = scopeFactory;
        _attendance = attendance;
        _bookings = bookings;
        _crm = crm;
        _payments = payments;
        _logger = logger;
    }

    public async Task<WalkInAdmissionResult> AdmitAsync(WalkInAdmission admission, PlatformActorId conductor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(admission.SlotId)), cancellationToken).ConfigureAwait(false);
        if (detail?.TenantId is not { } tenantGuid)
            return WalkInAdmissionResult.Failed("schedule.slot_not_found");
        var tenant = new TenantId(tenantGuid);

        // #7480 / DEC-276 item 4, DEC-281 — a person at a practitioner's class in a studio's hall must have an account and a code: the studio
        // has no client list for it (D27-G1), and a typed name or a picked client of the studio would put the person in the studio's CRM.
        // The phone-and-code add (ConductorPhoneAddClient) is the way in; this one is refused before anything is written.
        if (sp.GetRequiredService<ActorSlotBooker>().IsActorRouteInHall(detail.Owner, detail.TenantId, detail.Confidential))
            return WalkInAdmissionResult.Failed(AccountRequired);

        // Everything that can refuse comes BEFORE anything is written: who may conduct, whether the class is open to be marked,
        // and whether there is a seat — so a refusal leaves no CRM client and no booking behind (the order #6362 PR 4b set).
        if (!await _attendance.MayConductAsync(tenantGuid, admission.SlotId, conductor.Value, cancellationToken).ConfigureAwait(false))
            return WalkInAdmissionResult.Failed("act.not_conductor");

        var occurrenceId = await sp.GetRequiredService<FindOccurrenceBySlotQueryHandler>()
            .HandleAsync(new FindOccurrenceBySlotQuery(tenant, new SlotId(admission.SlotId)), cancellationToken).ConfigureAwait(false);
        var occurrence = occurrenceId is { } id
            ? await sp.GetRequiredService<GetActOccurrenceQueryHandler>()
                .HandleAsync(new GetActOccurrenceQuery(tenant, new ActOccurrenceId(id)), cancellationToken).ConfigureAwait(false)
            : null;
        if (occurrence is null || occurrence.Status == OccurrenceStatus.Sealed)
            return WalkInAdmissionResult.Failed(NotOpen);

        var bookingFacts = await sp.GetRequiredService<SlotStartLookup>()
            .FindBookingFactsAsync(tenant, admission.SlotId, cancellationToken).ConfigureAwait(false);
        if (bookingFacts is null)
            return WalkInAdmissionResult.Failed("booking.slot_not_found");

        var availability = await _bookings
            .GetSlotAvailabilityAsync(tenant, admission.SlotId, cancellationToken).ConfigureAwait(false);
        if (availability is not null && availability.BookedCount >= availability.Capacity)
            return WalkInAdmissionResult.Failed("booking.class_is_full");

        var client = await ResolveClientAsync(tenant, admission, cancellationToken).ConfigureAwait(false);
        if (client.ErrorCode is { } clientError)
            return WalkInAdmissionResult.Failed(clientError);
        var (clientId, displayName, linkedActor) = (client.ClientId, client.DisplayName, client.LinkedActor);

        // The booking. Capacity and duplicates are the aggregate's (Confirm), authoritative under the slot lock; the check above
        // only spared an orphan CRM client in the ordinary full-class case.
        Guid bookingId;
        try
        {
            var booking = await sp.GetRequiredService<CreateWalkInBookingHandler>().HandleAsync(
                new CreateWalkInBookingCommand(
                    tenant, new BookingClientId(clientId), new BookingSlotId(admission.SlotId), detail.Capacity, TenantSuspended: false,
                    BookerIsSlotInstructor: await sp.GetRequiredService<SlotInstructorBookerCheck>()
                        .ForClientAsync(tenant, clientId, admission.SlotId, cancellationToken).ConfigureAwait(false),
                    SlotStatusIsBookingOpen: bookingFacts.Value.IsBookingOpen,
                    MembershipId: await sp.GetRequiredService<UsableMembershipLookup>()
                        .FindForAsync(tenant, clientId, admission.SlotId, cancellationToken).ConfigureAwait(false),
                    SlotFormat: bookingFacts.Value.Format),
                cancellationToken).ConfigureAwait(false);
            bookingId = booking.Id;
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return WalkInAdmissionResult.Failed(ex.Message);
        }

        // The presence mark — a WalkIn part, so the trust edges stay dormant until the person confirms (the protection against a
        // host writing down an attendance nobody vouched for). A refusal withdraws the booking just made.
        var subject = linkedActor is { } actor
            ? TrustSubjectRef.From(new PlatformActorId(actor))
            : TrustSubjectRef.From(tenant, new FlowOS.Modules.Attendance.Domain.ValueObjects.ClientId(clientId));
        try
        {
            await sp.GetRequiredService<RecordStudentPresentHandler>().HandleAsync(
                new RecordStudentPresentCommand(tenant, new ActOccurrenceId(occurrence.OccurrenceId), subject, TrustSubjectRef.From(conductor), CommitKind.WalkIn,
                    ActingAsHost: await sp.GetRequiredService<ITenantHostResolver>().IsHostOfTenantAsync(tenant, conductor, cancellationToken).ConfigureAwait(false)),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return await WithdrawAsync(sp, tenant, bookingId, ex.Message, cancellationToken).ConfigureAwait(false);
        }

        var partId = await PartIdAsync(sp, tenant, occurrence.OccurrenceId, subject, cancellationToken).ConfigureAwait(false);

        if (admission.CashKopecks is not > 0)
            return new WalkInAdmissionResult(true, bookingId, clientId, partId, displayName);

        // Money last, on the booking. RequestAsync waits for the booking's single order writer (the outbox) before anything is
        // charged; a payment that is then refused leaves the admission standing — the person is in the room, and the roster's
        // «не оплачено» mark and «Прийняти» are how the rest is taken.
        var subjectForPayment = ClassPaymentSubject.Booking(bookingId);
        WalkInPaymentState state;
        try
        {
            state = await _payments.RequestAsync(admission.SlotId, subjectForPayment, conductor, cancellationToken).ConfigureAwait(false);
            if (state.Kind == WalkInPaymentKind.Payable)
                state = await _payments.RecordCashAsync(admission.SlotId, subjectForPayment, conductor, admission.CashKopecks.Value, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The booking and the presence mark are already written and stay: an exception here must reach the caller as a refused
            // PAYMENT on a successful admission, never as a failed admission over a live booking (review of #7908, Zenbook).
            _logger.LogError(
                ex, "Walk-in admission: booking {BookingId} on tenant {TenantId} was admitted but taking the cash threw. The person stays booked and present.",
                bookingId, tenant.Value);
            state = WalkInPaymentState.Refused(PaymentFailed);
        }

        return new WalkInAdmissionResult(true, bookingId, clientId, partId, displayName, state);
    }

    private async Task<(Guid ClientId, string DisplayName, Guid? LinkedActor, string? ErrorCode)> ResolveClientAsync(
        TenantId tenant, WalkInAdmission admission, CancellationToken cancellationToken)
    {
        if (admission.ClientId is { } existingId)
        {
            var existing = await _crm.GetClientAsync(tenant, existingId, cancellationToken).ConfigureAwait(false);
            return existing is null || existing.IsErased
                ? (default, string.Empty, null, ClientNotFound)
                : (existing.Id, $"{existing.FirstName} {existing.LastName}".Trim(), existing.LinkedActorId, null);
        }

        if (string.IsNullOrWhiteSpace(admission.FirstName) || string.IsNullOrWhiteSpace(admission.LastName))
            return (default, string.Empty, null, NameRequired);

        try
        {
            var created = await _crm.CreateClientAsync(tenant, admission.FirstName.Trim(), admission.LastName.Trim(), null, null, cancellationToken).ConfigureAwait(false);
            return (created.Id, $"{created.FirstName} {created.LastName}".Trim(), created.LinkedActorId, null);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return (default, string.Empty, null, ex.Message);
        }
    }

    // The compensation. If even this is refused the booking is left Confirmed with no presence mark — said out loud (a log line the
    // operator can act on and a code the surface can show), never swallowed, since the person is then booked and nowhere on the roster.
    private async Task<WalkInAdmissionResult> WithdrawAsync(
        IServiceProvider sp, TenantId tenant, Guid bookingId, string cause, CancellationToken cancellationToken)
    {
        try
        {
            await sp.GetRequiredService<CancelWalkInBookingHandler>()
                .HandleAsync(new CancelWalkInBookingCommand(tenant, new BookingId(bookingId)), cancellationToken).ConfigureAwait(false);
            return WalkInAdmissionResult.Failed(cause);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex, "Walk-in admission: presence was refused ({Cause}) and booking {BookingId} on tenant {TenantId} could NOT be withdrawn. "
                    + "It stays Confirmed with no presence mark — withdraw it by hand.", cause, bookingId, tenant.Value);
            return WalkInAdmissionResult.Failed(RollbackFailed);
        }
    }

    private static async Task<Guid?> PartIdAsync(
        IServiceProvider sp, TenantId tenant, Guid occurrenceId, TrustSubjectRef subject, CancellationToken cancellationToken)
    {
        var occurrence = await sp.GetRequiredService<GetActOccurrenceQueryHandler>()
            .HandleAsync(new GetActOccurrenceQuery(tenant, new ActOccurrenceId(occurrenceId)), cancellationToken).ConfigureAwait(false);
        return occurrence?.Parts.FirstOrDefault(p => p.Role == ActRole.Student && p.Subject == subject.Opaque && p.CommitKind == CommitKind.WalkIn)?.PartId;
    }
}
