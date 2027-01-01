// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using ClientOrigin = FlowOS.Modules.CRM.Domain.ValueObjects.ClientOrigin;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Identity;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Web.Account;
using FlowOS.Web.Booking;
using FlowOS.Web.Student;
using FlowOS.Web.Telegram;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using SlotId = FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId;

namespace FlowOS.Web.Attendance;

// #6362 — the conductor adds a person to their class by the person's phone: the number is typed on the
// teacher's device, a code goes to the person, and the person says it aloud (owner ruling 2026-09-26). The
// person ends with a platform account, is attached to the class — a booking before the start, a walk-in
// confirmed by their own code after it (DEC-148 rule 1) — and nobody is signed in: the teacher's session is
// untouched. Canon: docs/ui/components/EventDetail/spec.md → "Adding a person by phone".
public interface IConductorPhoneAddClient
{
    Task<PhoneAddSendResult> SendCodeAsync(Guid slotId, PlatformActorId actor, string phone, CancellationToken cancellationToken);

    Task<PhoneAddConfirmResult> ConfirmAsync(
        Guid slotId, PlatformActorId actor, string phone, string code, string? fullName, CancellationToken cancellationToken);
}

public enum PhoneAddSendKind { CodeSent, Refused }

// NeedsName: the number has no account, so the confirm step also asks the person's name and creates one.
// Whose account the number belongs to is deliberately NOT returned here: anyone can open a studio and so pass
// the gate above, and a name shown before the person gives their code would be a phone→name lookup for any
// number (security review of #6362). The name arrives with ConfirmAsync, once the person has consented.
public sealed record PhoneAddSendResult(PhoneAddSendKind Kind, bool NeedsName = false, string? ErrorCode = null)
{
    public static PhoneAddSendResult Refused(string code) => new(PhoneAddSendKind.Refused, ErrorCode: code);
}

public enum PhoneAddConfirmKind { Added, Refused }

// AsBooking: attached as a booking (before the start) rather than a walk-in. AlreadyOnClass: the person was on
// the class already and nothing new was made (re-adding is not an error — AC «idempotency»).
// WalkInPartId (#6362 PR 4b): the walk-in's part, which keys its payment order (WalkInPaymentOrderId); null for a booking.
// BookingId (#6397): the booking made — or found, on a re-add — before the start, which keys ITS order; null for a walk-in.
public sealed record PhoneAddConfirmResult(
    PhoneAddConfirmKind Kind, string? DisplayName = null, bool AsBooking = false, bool AlreadyOnClass = false, string? ErrorCode = null,
    Guid? WalkInPartId = null, Guid? BookingId = null)
{
    public static PhoneAddConfirmResult Refused(string code) => new(PhoneAddConfirmKind.Refused, ErrorCode: code);
}

public sealed class ConductorPhoneAddClient : IConductorPhoneAddClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IAttendanceAdminClient _attendance;
    private readonly IBookingAdminClient _bookings;
    private readonly ConductorPhoneAddRateLimiter _rateLimiter;
    private readonly TimeProvider _clock;
    private readonly ILogger<ConductorPhoneAddClient> _logger;

    public ConductorPhoneAddClient(
        IServiceScopeFactory scopeFactory,
        IAttendanceAdminClient attendance,
        IBookingAdminClient bookings,
        ConductorPhoneAddRateLimiter rateLimiter,
        TimeProvider clock,
        ILogger<ConductorPhoneAddClient> logger)
    {
        _scopeFactory = scopeFactory;
        _attendance = attendance;
        _bookings = bookings;
        _rateLimiter = rateLimiter;
        _clock = clock;
        _logger = logger;
    }

    public async Task<PhoneAddSendResult> SendCodeAsync(Guid slotId, PlatformActorId actor, string phone, CancellationToken cancellationToken)
    {
        if (!AccountPhoneKey.TryCreate(phone, out var phoneKey))
            return PhoneAddSendResult.Refused("account.phone_key_invalid");

        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var detail = await LoadAsync(sp, slotId, cancellationToken).ConfigureAwait(false);
        if (detail is null)
            return PhoneAddSendResult.Refused("schedule.slot_not_found");
        if (await RefusalForAsync(sp, detail, actor, cancellationToken).ConfigureAwait(false) is { } refusal)
            return PhoneAddSendResult.Refused(refusal);

        // A teacher can make a stranger's phone receive a code, so the send is bounded per teacher AND per
        // number, in a partition of its own — not a share of the public page's budget (#5063).
        if (!_rateLimiter.TryAcquire(actor, phoneKey))
            return PhoneAddSendResult.Refused("phone_add.rate_limited");

        var users = sp.GetRequiredService<UserManager<FlowOSUser>>();
        var standing = await PublicBookingPhoneStandingLookup.ResolveAsync(users, phoneKey, cancellationToken).ConfigureAwait(false);
        if (PublicBookingPhoneStandingLookup.RefusalCode(standing) is { } held)
            return PhoneAddSendResult.Refused(held);

        try
        {
            await SendAsync(sp, phoneKey, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message.StartsWith("auth.", StringComparison.Ordinal))
        {
            _logger.LogWarning(ex, "Conductor phone-add: the code for slot {SlotId} could not be sent", slotId);
            return PhoneAddSendResult.Refused(ex.Message);
        }

        return new PhoneAddSendResult(PhoneAddSendKind.CodeSent, NeedsName: standing == PublicBookingPhoneStanding.NoAccount);
    }

    public async Task<PhoneAddConfirmResult> ConfirmAsync(
        Guid slotId, PlatformActorId actor, string phone, string code, string? fullName, CancellationToken cancellationToken)
    {
        if (!AccountPhoneKey.TryCreate(phone, out var phoneKey))
            return PhoneAddConfirmResult.Refused("account.phone_key_invalid");
        if (string.IsNullOrWhiteSpace(code))
            return PhoneAddConfirmResult.Refused("otp_code_required");

        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var detail = await LoadAsync(sp, slotId, cancellationToken).ConfigureAwait(false);
        if (detail?.TenantId is not { } tenantGuid)
            return PhoneAddConfirmResult.Refused("schedule.slot_not_found");
        if (await RefusalForAsync(sp, detail, actor, cancellationToken).ConfigureAwait(false) is { } refusal)
            return PhoneAddConfirmResult.Refused(refusal);
        var tenant = new TenantId(tenantGuid);

        // Asked again, BEFORE the code is spent (#6230): an account may have appeared since the send.
        var users = sp.GetRequiredService<UserManager<FlowOSUser>>();
        var standing = await PublicBookingPhoneStandingLookup.ResolveAsync(users, phoneKey, cancellationToken).ConfigureAwait(false);
        if (PublicBookingPhoneStandingLookup.RefusalCode(standing) is { } held)
            return PhoneAddConfirmResult.Refused(held);

        var firstName = string.Empty;
        var lastName = string.Empty;
        if (standing == PublicBookingPhoneStanding.NoAccount && !PublicBookingGuestName.TrySplit(fullName, out firstName, out lastName))
            return PhoneAddConfirmResult.Refused("booking.guest_name_required");

        AccountPhoneKey confirmedPhone;
        try
        {
            confirmedPhone = await sp.GetRequiredService<VerifyPhoneVerificationCodeHandler>().HandleAsync(
                new VerifyPhoneVerificationCodeCommand(phoneKey.Value, code, PhoneOtpPurpose.ConductorAddsParticipant),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex)
        {
            return PhoneAddConfirmResult.Refused(ex.Message);
        }

        var confirmedAt = _clock.GetUtcNow();
        var user = await users.FindByNameAsync(confirmedPhone.Value).ConfigureAwait(false);
        if (user is null)
        {
            if (standing != PublicBookingPhoneStanding.NoAccount)
                return PhoneAddConfirmResult.Refused("create_failed");

            // The conflict question once more, at the write — only a holder appearing in between can trip it
            // (the same belt PublicBookingGuestRegisterEndpoints wears at the same line).
            if (await AccountPhoneConflictLookup.FindAsync(users, confirmedPhone, excluding: null, cancellationToken).ConfigureAwait(false) is not null)
                return PhoneAddConfirmResult.Refused("phone_held_by_another_sign_in");

            user = FlowOSUser.CreatePlatformUser(confirmedPhone, email: null, attribution: null);
            // TRUE — the code just verified above proved it; there is no other way to reach this line.
            user.PhoneNumberConfirmed = true;
            var created = await users.CreateAsync(user).ConfigureAwait(false);
            if (!created.Succeeded)
                return PhoneAddConfirmResult.Refused("create_failed");

            await AccountEndpoints.ProvisionStudentForNewUserAsync(
                user, $"{firstName} {lastName}", users, sp.GetRequiredService<RoleManager<FlowOSRole>>(),
                sp.GetRequiredService<ActivateStudentFacetHandler>(), cancellationToken).ConfigureAwait(false);
            // D52-X60a — the device and the request are the teacher's, so the person's language is unknown: Ukrainian.
            sp.GetRequiredService<FlowOS.Web.Conversations.FounderWelcome>().QueueStudent(PlatformActorId.From(user.Id), personsOwnRequest: false);
        }
        // Deliberately NO SignInAsync: the device is the teacher's, and so is the session on it.

        var person = PlatformActorId.From(user.Id);
        var displayName = (await sp.GetRequiredService<IStudentClient>()
            .GetOwnProfileAsync(person, cancellationToken).ConfigureAwait(false))?.DisplayName ?? $"{firstName} {lastName}".Trim();

        return confirmedAt < detail.StartUtc
            ? await AttachAsBookingAsync(sp, tenant, detail, person, displayName, cancellationToken).ConfigureAwait(false)
            : await AttachAsWalkInAsync(sp, tenant, detail, actor, person, displayName, confirmedAt, cancellationToken).ConfigureAwait(false);
    }

    private async Task<PhoneAddConfirmResult> AttachAsBookingAsync(
        IServiceProvider sp, TenantId tenant, EventDetailDto detail, PlatformActorId person, string displayName, CancellationToken cancellationToken)
    {
        if (await TryAttachOnActorRouteAsync(sp, tenant, detail, person, displayName, cancellationToken).ConfigureAwait(false) is { } onActorRoute)
            return onActorRoute;

        var linkCommand = await sp.GetRequiredService<ILinkedClientCommandLookup>().ForAsync(tenant, person, ClientOrigin.ConductorPhone, cancellationToken).ConfigureAwait(false);
        var clientId = await sp.GetRequiredService<ResolveOrCreateLinkedClientHandler>().HandleAsync(linkCommand, cancellationToken).ConfigureAwait(false);

        try
        {
            // The #6125 host-add path, unchanged: the same call «Додати запис» makes for a picked client.
            var booking = await _bookings.CreateBookingAsync(tenant, clientId.Value, detail.SlotId, detail.Capacity, cancellationToken).ConfigureAwait(false);
            return new PhoneAddConfirmResult(PhoneAddConfirmKind.Added, displayName, AsBooking: true, BookingId: booking.Id);
        }
        catch (InvalidOperationException ex) when (ex.Message == "booking.duplicate_active_booking")
        {
            // The booking that exists is the one phase 3 charges; the duplicate refusal names none, so it is read back.
            var existing = (await sp.GetRequiredService<IBookingRepository>()
                    .GetBySlotAsync(tenant, new BookingSlotId(detail.SlotId), cancellationToken).ConfigureAwait(false))
                .FirstOrDefault(b => b.Status == BookingStatus.Confirmed && b.SubjectKind == BookingSubjectKind.Client && b.SubjectId == clientId.Value);
            return new PhoneAddConfirmResult(PhoneAddConfirmKind.Added, displayName, AsBooking: true, AlreadyOnClass: true, BookingId: existing?.Id.Value);
        }
        catch (InvalidOperationException ex) when (FlowOS.BuildingBlocks.Application.Errors.DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return PhoneAddConfirmResult.Refused(ex.Message);
        }
    }

    // #7480 — a practitioner's class in this studio's hall is booked for the person by the practitioner's route: the person is the booking's
    // subject under the hall's tenant and the studio gets no CRM client. Null when the class is on the studio's own route.
    internal static async Task<PhoneAddConfirmResult?> TryAttachOnActorRouteAsync(
        IServiceProvider sp, TenantId tenant, EventDetailDto detail, PlatformActorId person, string displayName, CancellationToken cancellationToken)
    {
        var slot = await sp.GetRequiredService<IScheduleSlotRepository>()
            .FindAsync(new ScheduleSlotId(detail.SlotId), tenant, cancellationToken).ConfigureAwait(false);
        var booker = sp.GetRequiredService<ActorSlotBooker>();
        if (slot is null || !booker.CanBook(slot))
            return null;

        try
        {
            var booking = await booker.BookAsync(slot, person, BookingAuthor.Host, detail.InstructorActorId == person.Value, cancellationToken).ConfigureAwait(false);
            return new PhoneAddConfirmResult(PhoneAddConfirmKind.Added, displayName, AsBooking: true, BookingId: booking.Id);
        }
        catch (InvalidOperationException ex) when (ex.Message == "booking.duplicate_active_booking")
        {
            var existing = (await sp.GetRequiredService<IBookingRepository>()
                    .GetBySlotAsync(tenant, new BookingSlotId(detail.SlotId), cancellationToken).ConfigureAwait(false))
                .FirstOrDefault(b => b.Status == BookingStatus.Confirmed && b.SubjectKind == BookingSubjectKind.PlatformActor && b.SubjectId == person.Value);
            return new PhoneAddConfirmResult(PhoneAddConfirmKind.Added, displayName, AsBooking: true, AlreadyOnClass: true, BookingId: existing?.Id.Value);
        }
        catch (InvalidOperationException ex) when (FlowOS.BuildingBlocks.Application.Errors.DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return PhoneAddConfirmResult.Refused(ex.Message);
        }
    }

    // internal, not private: FlowOS.Tests.Component exercises the walk-in branches directly (#11443), as it does TryAttachOnActorRouteAsync below.
    internal async Task<PhoneAddConfirmResult> AttachAsWalkInAsync(
        IServiceProvider sp, TenantId tenant, EventDetailDto detail, PlatformActorId actor, PlatformActorId person, string displayName,
        DateTimeOffset confirmedAt, CancellationToken cancellationToken)
    {
        // The conduct key opens the occurrence implicitly (#2488); a teacher who went straight to adding a
        // latecomer must not find nothing to add them to.
        var opened = await _attendance.OpenOccurrenceForSlotAsync(tenant.Value, detail.SlotId, actor.Value, cancellationToken).ConfigureAwait(false);
        if (opened.Kind == OpenOccurrenceResultKind.Refused)
            return PhoneAddConfirmResult.Refused(opened.ErrorCode ?? "act.not_conductor");

        var occurrenceId = await sp.GetRequiredService<FindOccurrenceBySlotQueryHandler>()
            .HandleAsync(new FindOccurrenceBySlotQuery(tenant, new SlotId(detail.SlotId)), cancellationToken).ConfigureAwait(false);
        if (occurrenceId is null)
            return PhoneAddConfirmResult.Refused("act.occurrence_not_found");

        var occurrence = await sp.GetRequiredService<GetActOccurrenceQueryHandler>()
            .HandleAsync(new GetActOccurrenceQuery(tenant, new ActOccurrenceId(occurrenceId.Value)), cancellationToken).ConfigureAwait(false);
        var alreadyConfirmed = occurrence?.Parts.Any(p =>
            p.Role == ActRole.Student && p.Subject == person.Value && p.Fulfilment == PartFulfilment.Present && p.SelfAttested) ?? false;

        // #6398 — resolved once, here, at admission: the same read-once discipline BookingAdminClient
        // uses for Booking.MembershipId (#3096/#3104), so the seal later draws on whatever was true when
        // the person walked in rather than re-deriving it at spend time. Null is pay-per-class, not a
        // failure. Mirrors WalkInPaymentClient.HoldsUsableMembershipAsync's own client lookup.
        var client = await sp.GetRequiredService<IClientRepository>()
            .FindByLinkedActorAsync(tenant, person, cancellationToken).ConfigureAwait(false);
        var membershipId = client is null
            ? null
            : await sp.GetRequiredService<UsableMembershipLookup>()
                .FindForAsync(tenant, client.Id.Value, detail.SlotId, cancellationToken).ConfigureAwait(false);

        // DEC-390 item 5 (#9161): a class that is already sealed takes the person through the correction path — the same window, the same
        // conductor-or-owner check, the same letter — never AttachConfirmedWalkIn, which is the open class's door.
        if (occurrence?.Status == OccurrenceStatus.Sealed)
        {
            var added = await _attendance.AddWalkInAfterSealAsync(
                tenant.Value, occurrenceId.Value, person.Value, actor.Value, cancellationToken, membershipId).ConfigureAwait(false);
            if (!added.IsSuccess)
                return PhoneAddConfirmResult.Refused(added.ErrorCode ?? "act.not_conductor");
        }
        else
        {
            try
            {
                await sp.GetRequiredService<AttachConfirmedWalkInHandler>().HandleAsync(
                    new AttachConfirmedWalkInCommand(
                        tenant, new ActOccurrenceId(occurrenceId.Value), TrustSubjectRef.From(person), TrustSubjectRef.From(actor), confirmedAt,
                        membershipId,
                        ActingAsHost: await sp.GetRequiredService<ITenantHostResolver>().IsHostOfTenantAsync(tenant, actor, cancellationToken).ConfigureAwait(false)),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex) when (FlowOS.BuildingBlocks.Application.Errors.DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                return PhoneAddConfirmResult.Refused(ex.Message);
            }
        }

        // Re-read after the attach: the part it laid (or found) is what the payment phase keys the order by. A booked
        // person who confirmed stays a booking (AttachConfirmedWalkIn keeps its CommitKind) and has no walk-in order.
        var attached = await sp.GetRequiredService<GetActOccurrenceQueryHandler>()
            .HandleAsync(new GetActOccurrenceQuery(tenant, new ActOccurrenceId(occurrenceId.Value)), cancellationToken).ConfigureAwait(false);
        var walkInPart = attached?.Parts.FirstOrDefault(p => p.Role == ActRole.Student && p.Subject == person.Value && p.CommitKind == CommitKind.WalkIn);

        return new PhoneAddConfirmResult(PhoneAddConfirmKind.Added, displayName, AlreadyOnClass: alreadyConfirmed, WalkInPartId: walkInPart?.PartId);
    }

    // Who may add by phone (canon table): before the start, a Host of the studio or the class's teacher —
    // the #6125 audience plus the teacher; from the start, the conductor only (DEC-147). Never a cancelled class.
    private async Task<string?> RefusalForAsync(IServiceProvider sp, EventDetailDto detail, PlatformActorId actor, CancellationToken cancellationToken)
    {
        if (detail.TenantId is not { } tenantGuid)
            return "schedule.slot_not_found";
        if (detail.Status == "Cancelled")
            return "schedule.slot_cancelled";

        if (_clock.GetUtcNow() < detail.StartUtc)
        {
            var isTeacher = detail.InstructorActorId == actor.Value;
            var isHost = await sp.GetRequiredService<ITenantHostResolver>()
                .IsHostOfTenantAsync(new TenantId(tenantGuid), actor, cancellationToken).ConfigureAwait(false);
            return isTeacher || isHost ? null : "act.not_conductor";
        }

        return await _attendance.MayConductAsync(tenantGuid, detail.SlotId, actor.Value, cancellationToken).ConfigureAwait(false)
            ? null
            : "act.not_conductor";
    }

    private static Task<EventDetailDto?> LoadAsync(IServiceProvider sp, Guid slotId, CancellationToken cancellationToken)
        => sp.GetRequiredService<GetEventDetailHandler>().HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken);

    // Telegram first where an active binding proves it works for this number, SMS otherwise — the channel
    // every phone door uses (PublicBookingPhoneOtpChannel). The message says why the code came, so an
    // unexpected one can be ignored — in FIXED words only: a class title is free text any studio owner writes,
    // and splicing it into a FlowOS-branded message to a number they typed would hand them the platform's
    // sender for their own text (security review of #6362).
    private static async Task SendAsync(IServiceProvider sp, AccountPhoneKey phoneKey, CancellationToken cancellationToken)
    {
        var send = sp.GetRequiredService<SendPhoneVerificationCodeHandler>();
        var telegram = sp.GetRequiredService<IPlatformTelegramBotSender>();
        static string Compose(string code) =>
            $"FlowOS: {code} — код, щоб вас додали до заняття. Назвіть його викладачу. Якщо ви не на занятті — просто проігноруйте.";

        var chatId = await PhoneDoorChannel.ResolveActiveTelegramChatIdAsync(
            phoneKey, sp.GetRequiredService<UserManager<FlowOSUser>>(), sp.GetRequiredService<IPlatformTelegramBindingRepository>(),
            telegram.IsConfigured, cancellationToken).ConfigureAwait(false);

        if (chatId is not null)
        {
            var (otp, delivered) = await PhoneDoorChannel.SendVerificationCodeViaTelegramAsync(
                chatId.Value, phoneKey, PhoneOtpPurpose.ConductorAddsParticipant, send, telegram, Compose, cancellationToken).ConfigureAwait(false);
            if (!delivered)
                await send.SendIssuedAsync(otp, Compose, cancellationToken).ConfigureAwait(false);
            return;
        }

        var issued = await send.IssueAsync(phoneKey, PhoneOtpPurpose.ConductorAddsParticipant, cancellationToken).ConfigureAwait(false);
        await send.SendIssuedAsync(issued, Compose, cancellationToken).ConfigureAwait(false);
    }
}
