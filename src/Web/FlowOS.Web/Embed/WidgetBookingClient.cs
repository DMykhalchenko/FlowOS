// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Identity;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Web.Booking;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Telegram;
using Microsoft.AspNetCore.Identity;
using ClientOrigin = FlowOS.Modules.CRM.Domain.ValueObjects.ClientOrigin;
using MarketingConsentBasis = FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentBasis;
using MarketingConsentChannel = FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentChannel;
using MarketingConsentWording = FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentWording;

namespace FlowOS.Web.Embed;

// How a chosen class can be booked from inside the frame (ADR-0024 §5).
public enum WidgetBookingPath
{
    // The class no longer exists for a visitor (gone, closed, started).
    Gone,

    // Settled at the studio, or free: the frame books it.
    InFrame,

    // The studio requires prepayment: the frame hands off to the full booking page and offers no confirm.
    HandOff,
}

public sealed record WidgetSlotTerms(WidgetBookingPath Path, long? PriceKopecks, bool OffersOnlinePayment);

public enum WidgetPhoneStep
{
    // No account holds this number: ask for a name, then send the code.
    NeedName,

    // The code is on its way.
    CodeSent,

    // The number cannot be tied to one account (#5403): the full page's sign-in has to sort it out.
    HandOff,
}

// Refusal is a domain/OTP message key when the step did not happen; Step is set otherwise.
// RetryAfterSeconds follows a resend the server refused as too soon (D28-C2); AttemptsLeft follows a wrong code (D28-C1).
public sealed record WidgetPhoneResult(WidgetPhoneStep? Step, string? Refusal, string? Phone, int? RetryAfterSeconds = null);

// Proof that a phone was verified by a code IN THIS CIRCUIT. Only the client mints one (internal ctor),
// and the page holds it in server memory — it is never a value a browser can supply. It lets a visitor
// whose class filled up between the code and the confirm pick another class without a second SMS.
public sealed class WidgetPhoneProof
{
    internal WidgetPhoneProof(string phone, bool hasAccount, DateTimeOffset expiresAt)
    {
        Phone = phone;
        HasAccount = hasAccount;
        ExpiresAt = expiresAt;
    }

    public string Phone { get; }
    public bool HasAccount { get; }
    public DateTimeOffset ExpiresAt { get; }
}

public sealed record WidgetVerifyResult(WidgetPhoneProof? Proof, string? Refusal, int? AttemptsLeft = null);

public enum WidgetSettlement { Free, PayAtStudio, Membership, FreeTrial, DiscountedTrial }

public sealed record WidgetBookingResult(bool Booked, string? Refusal, WidgetSettlement Settlement, long? AmountKopecks)
{
    public static WidgetBookingResult Refused(string key) => new(false, key, WidgetSettlement.Free, null);
}

// #7250, ADR-0024 §5 — booking from inside the frame. The frame has no cookie, so nobody is signed in
// and nothing here signs anyone in: the visitor proves a phone with a code, and the booking is made for
// the CRM client that phone belongs to — an unlinked one for a number with no account (the booking
// page's own guest branch, #6215), or the account's own linked client when exactly one account is keyed
// by it (owner ruling 2026-10-10). Online payment, account creation and sign-in are not reachable from
// here; the page hands those to /s/{slug}/book/{slotId}.
public interface IWidgetBookingClient
{
    Task<WidgetSlotTerms> GetTermsAsync(string slug, Guid slotId, CancellationToken cancellationToken);

    // Asks whose number this is BEFORE any code is sent (flowos-ops#2085): a number with no account needs
    // a name first, a number with one account gets its code at once, anything else is handed off unspent.
    Task<WidgetPhoneResult> SubmitPhoneAsync(string? phone, string clientIp, CancellationToken cancellationToken);

    Task<WidgetPhoneResult> SendCodeAsync(string? phone, string? fullName, CancellationToken cancellationToken);

    Task<WidgetVerifyResult> VerifyAsync(string? phone, string? code, CancellationToken cancellationToken);

    /// <param name="attribution">
    /// #7256 — where the visitor came from, as the page built it from the frame URL (<see cref="WidgetAttribution"/>).
    /// </param>
    /// <param name="news">DEC-457 — what the «Новини простору» switch says: left on, turned on, or null when it is off.</param>
    Task<WidgetBookingResult> BookAsync(
        string slug, Guid slotId, WidgetPhoneProof proof, string? fullName, AttributionInfo? attribution,
        MarketingConsentBasis? news, CancellationToken cancellationToken);
}

public sealed class WidgetBookingClient : IWidgetBookingClient
{
    public const string HandOffRequired = "widget.handoff_required";
    public const string ProofExpired = "widget.phone_proof_expired";
    public const string NameRequired = "booking.guest_name_required";
    public const string PhoneInvalid = "account.phone_key_invalid";
    public const string CodeRequired = "otp_code_required";
    public const string RateLimited = "guest_rate_limited";
    public const string Unexpected = "guest_unexpected_error";

    internal static readonly TimeSpan ProofLifetime = TimeSpan.FromMinutes(15);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly PublicBookingPhoneStandingRateLimiter _standingRateLimiter;
    private readonly TimeProvider _clock;
    private readonly ILogger<WidgetBookingClient> _logger;

    public WidgetBookingClient(
        IServiceScopeFactory scopeFactory,
        PublicBookingPhoneStandingRateLimiter standingRateLimiter,
        ILogger<WidgetBookingClient> logger,
        TimeProvider? clock = null)
    {
        _scopeFactory = scopeFactory;
        _standingRateLimiter = standingRateLimiter;
        _logger = logger;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<WidgetSlotTerms> GetTermsAsync(string slug, Guid slotId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return (await ResolveTermsAsync(scope.ServiceProvider, slug, slotId, cancellationToken).ConfigureAwait(false)).Terms;
    }

    public async Task<WidgetPhoneResult> SubmitPhoneAsync(string? phone, string clientIp, CancellationToken cancellationToken)
    {
        if (!AccountPhoneKey.TryCreate(phone ?? string.Empty, out var phoneKey))
            return new WidgetPhoneResult(null, PhoneInvalid, null);

        // The SAME per-IP counter the booking page and its register door spend for the identical question
        // (#6246): this surface must not be the cheaper way to ask whether a number has an account.
        if (!_standingRateLimiter.TryAcquire(clientIp))
            return new WidgetPhoneResult(null, RateLimited, phoneKey.Value);

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var standing = await PublicBookingPhoneStandingLookup.ResolveAsync(users, phoneKey, cancellationToken).ConfigureAwait(false);

            return standing switch
            {
                PublicBookingPhoneStanding.NoAccount => new WidgetPhoneResult(WidgetPhoneStep.NeedName, null, phoneKey.Value),
                PublicBookingPhoneStanding.SignIn => await SendAsync(scope.ServiceProvider, phoneKey, cancellationToken).ConfigureAwait(false),
                _ => new WidgetPhoneResult(WidgetPhoneStep.HandOff, null, phoneKey.Value),
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Booking widget: phone standing lookup failed");
            return new WidgetPhoneResult(null, Unexpected, phoneKey.Value);
        }
    }

    public async Task<WidgetPhoneResult> SendCodeAsync(string? phone, string? fullName, CancellationToken cancellationToken)
    {
        if (!AccountPhoneKey.TryCreate(phone ?? string.Empty, out var phoneKey))
            return new WidgetPhoneResult(null, PhoneInvalid, null);

        // Before the code is sent, never after: a code spent on a form that then refuses the name is an SMS wasted.
        if (!PublicBookingGuestName.TrySplit(fullName, out _, out _))
            return new WidgetPhoneResult(null, NameRequired, phoneKey.Value);

        await using var scope = _scopeFactory.CreateAsyncScope();
        return await SendAsync(scope.ServiceProvider, phoneKey, cancellationToken).ConfigureAwait(false);
    }

    public async Task<WidgetVerifyResult> VerifyAsync(string? phone, string? code, CancellationToken cancellationToken)
    {
        if (!AccountPhoneKey.TryCreate(phone ?? string.Empty, out var phoneKey))
            return new WidgetVerifyResult(null, PhoneInvalid);
        if (string.IsNullOrWhiteSpace(code))
            return new WidgetVerifyResult(null, CodeRequired);

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var services = scope.ServiceProvider;
            var users = services.GetRequiredService<UserManager<FlowOSUser>>();

            // Asked again BEFORE the code is spent: an account may have appeared (or split) since the phone step.
            var standing = await PublicBookingPhoneStandingLookup.ResolveAsync(users, phoneKey, cancellationToken).ConfigureAwait(false);
            if (PublicBookingPhoneStandingLookup.RefusalCode(standing) is not null)
                return new WidgetVerifyResult(null, HandOffRequired);

            var confirmed = await services.GetRequiredService<VerifyPhoneVerificationCodeHandler>().HandleAsync(
                new VerifyPhoneVerificationCodeCommand(phoneKey.Value, code.Trim(), PhoneOtpPurpose.UnauthenticatedBooking),
                cancellationToken).ConfigureAwait(false);

            return new WidgetVerifyResult(
                new WidgetPhoneProof(confirmed.Value, standing == PublicBookingPhoneStanding.SignIn, _clock.GetUtcNow() + ProofLifetime),
                null);
        }
        catch (InvalidOperationException ex)
        {
            return new WidgetVerifyResult(null, ex.Message, (ex as PhoneOtpRefusedException)?.AttemptsLeft);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Booking widget: code verification failed with an unexplained exception");
            return new WidgetVerifyResult(null, Unexpected);
        }
    }

    public async Task<WidgetBookingResult> BookAsync(
        string slug, Guid slotId, WidgetPhoneProof proof, string? fullName, AttributionInfo? attribution,
        MarketingConsentBasis? news, CancellationToken cancellationToken)
    {
        if (proof.ExpiresAt <= _clock.GetUtcNow())
            return WidgetBookingResult.Refused(ProofExpired);

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var services = scope.ServiceProvider;

            // Re-read at the moment of the write, never trusted from what the sheet last showed: the class
            // may have closed, and the studio may have switched to required prepayment, since it was listed.
            var (terms, slot) = await ResolveTermsAsync(services, slug, slotId, cancellationToken).ConfigureAwait(false);
            if (slot is null || terms.Path == WidgetBookingPath.Gone)
                return WidgetBookingResult.Refused("booking.slot_not_open_for_booking");
            if (terms.Path == WidgetBookingPath.HandOff)
                return WidgetBookingResult.Refused(HandOffRequired);

            // #7480 — a practitioner's class in this studio's hall is not the studio's to book into: the frame would mint the studio a CRM
            // client for it. It carries no settlement the frame can state either (the studio is not who is paid), so it is handed to the
            // booking page, which books it by the practitioner's route.
            var ownedSlot = await services.GetRequiredService<IScheduleSlotRepository>()
                .FindAsync(new ScheduleSlotId(slotId), slot.TenantId, cancellationToken).ConfigureAwait(false);
            if (ownedSlot is not null && services.GetRequiredService<ActorSlotBooker>().CanBook(ownedSlot))
                return WidgetBookingResult.Refused(HandOffRequired);

            var users = services.GetRequiredService<UserManager<FlowOSUser>>();
            var keyed = await users.FindByNameAsync(proof.Phone).ConfigureAwait(false);

            Guid crmClientId;
            var actorId = new PlatformActorId(Guid.Empty);
            if (keyed is not null)
            {
                // The number is keyed to an account: book as THAT account's linked client. Proven by the
                // code and by nothing else — no session is created and no cookie is written.
                if (!AccountPhoneKey.TryCreate(proof.Phone, out var phoneKey)
                    || await PublicBookingPhoneStandingLookup.ResolveAsync(users, phoneKey, cancellationToken).ConfigureAwait(false)
                        != PublicBookingPhoneStanding.SignIn)
                    return WidgetBookingResult.Refused(HandOffRequired);

                actorId = PlatformActorId.From(keyed.Id);
                var link = await services.GetRequiredService<ILinkedClientCommandLookup>()
                    .ForAsync(slot.TenantId, actorId, ClientOrigin.Booking, cancellationToken).ConfigureAwait(false);
                crmClientId = (await services.GetRequiredService<ResolveOrCreateLinkedClientHandler>()
                    .HandleAsync(link, cancellationToken).ConfigureAwait(false)).Value;
            }
            else
            {
                // An account that existed when the code was verified is gone, or one never existed and a
                // holder under another key appeared since: neither is a guest, and neither is guessed at.
                if (proof.HasAccount
                    || !AccountPhoneKey.TryCreate(proof.Phone, out var phoneKey)
                    || await PublicBookingPhoneStandingLookup.ResolveAsync(users, phoneKey, cancellationToken).ConfigureAwait(false)
                        != PublicBookingPhoneStanding.NoAccount)
                    return WidgetBookingResult.Refused(HandOffRequired);

                if (!PublicBookingGuestName.TrySplit(fullName, out var firstName, out var lastName))
                    return WidgetBookingResult.Refused(NameRequired);

                // GdprConsentGiven: a phone-verified visitor giving a name to complete a booking is the consent
                // act — the same reading the booking page's own guest branch takes (flowos-ops#2085 follow-up).
                crmClientId = (await services.GetRequiredService<ResolveOrCreateUnlinkedClientHandler>().HandleAsync(
                    new ResolveOrCreateUnlinkedClientCommand(slot.TenantId, firstName, lastName, proof.Phone, null, GdprConsentGiven: true),
                    cancellationToken).ConfigureAwait(false)).Value;
            }

            var tenantStatus = services.GetRequiredService<ITenantStatusQuery>();
            var suspended = await tenantStatus.GetStatusAsync(slot.TenantId, cancellationToken).ConfigureAwait(false) == TenantStatus.Suspended;
            var bookingClosed = !await tenantStatus.IsBookingOpenAsync(slot.TenantId, _clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
            var bookerIsSlotInstructor = await services.GetRequiredService<IsActorSlotInstructorHandler>().HandleAsync(
                new IsActorSlotInstructorQuery(new ScheduleSlotId(slotId), actorId), cancellationToken).ConfigureAwait(false);
            var membershipId = await services.GetRequiredService<UsableMembershipLookup>()
                .FindForAsync(slot.TenantId, crmClientId, slotId, cancellationToken).ConfigureAwait(false);
            var priced = slot.PriceKopecks is > 0;
            var trial = await services.GetRequiredService<TrialEligibilityLookup>()
                .ResolveAsync(slot.TenantId, crmClientId, slotId, slot.Discipline, slot.PriceKopecks, slot.EventType, cancellationToken).ConfigureAwait(false);

            await services.GetRequiredService<CreateBookingHandler>().HandleAsync(new CreateBookingCommand(
                slot.TenantId, new ClientId(crmClientId), new SlotId(slotId),
                slot.Capacity, suspended, bookerIsSlotInstructor, slot.StartUtc,
                SlotStatusIsBookingOpen: true,
                SlotIsConfidential: slot.Confidential,
                BookedThrough: FlowOS.Modules.Booking.Domain.ValueObjects.BookedThrough.PublicPage,
                TenantBookingClosed: bookingClosed,
                MembershipId: membershipId,
                Attribution: attribution,
                // The frame has no storage, so the frame's own address is both the first and the last touch.
                LastTouch: attribution,
                TrialRequested: trial.TrialApplies,
                SlotIsRegularClass: TrialEligibilityLookup.IsRegularClass(slot.EventType),
                HasPriorConfirmedBookingInDiscipline: trial.HasPriorInDiscipline,
                TrialIsDiscounted: trial.IsDiscounted,
                SlotFormat: FlowOS.Web.Booking.AttendanceModeDefaults.Parse(slot.Format),
                AttendanceMode: FlowOS.Web.Booking.AttendanceModeDefaults.For(FlowOS.Web.Booking.AttendanceModeDefaults.Parse(slot.Format)),
                // DEC-281 / DEC-298 — consent by the act of booking, at the widget: the platform terms and policy in force now.
                Consent: await services.GetRequiredService<FlowOS.Web.Booking.IPlatformConsentResolver>()
                    .ResolveAsync(FlowOS.Modules.Booking.Domain.ValueObjects.ConsentChannel.Widget, _clock.GetUtcNow(), cancellationToken).ConfigureAwait(false))
            { Author = BookingAuthor.Person }, cancellationToken).ConfigureAwait(false);

            // DEC-281 item 2, DEC-457 — the news of the space, only for a booking that was made.
            if (news is { } basis)
                await services.GetRequiredService<GiveMarketingConsentHandler>().HandleAsync(new GiveMarketingConsentCommand(
                    slot.TenantId, new FlowOS.Modules.CRM.Domain.ValueObjects.ClientId(crmClientId), MarketingConsentWording.CurrentVersion, MarketingConsentChannel.Widget, basis), cancellationToken).ConfigureAwait(false);

            return membershipId is not null
                ? new WidgetBookingResult(true, null, WidgetSettlement.Membership, null)
                : trial is { TrialApplies: true, IsDiscounted: false }
                    ? new WidgetBookingResult(true, null, WidgetSettlement.FreeTrial, null)
                    : trial.IsDiscounted
                        ? new WidgetBookingResult(true, null, WidgetSettlement.DiscountedTrial, trial.DiscountedPriceKopecks)
                        : priced
                            ? new WidgetBookingResult(true, null, WidgetSettlement.PayAtStudio, slot.PriceKopecks)
                            : new WidgetBookingResult(true, null, WidgetSettlement.Free, null);
        }
        catch (InvalidOperationException ex)
        {
            return WidgetBookingResult.Refused(ex.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Booking widget: booking failed on slot {SlotId} with an unexplained exception", slotId);
            return WidgetBookingResult.Refused(Unexpected);
        }
    }

    private async Task<WidgetPhoneResult> SendAsync(IServiceProvider services, AccountPhoneKey phoneKey, CancellationToken cancellationToken)
    {
        try
        {
            await PublicBookingPhoneOtpChannel.SendAsync(
                phoneKey,
                services.GetRequiredService<SendPhoneVerificationCodeHandler>(),
                services.GetRequiredService<UserManager<FlowOSUser>>(),
                services.GetRequiredService<IPlatformTelegramBindingRepository>(),
                services.GetRequiredService<IPlatformTelegramBotSender>(),
                cancellationToken).ConfigureAwait(false);
            return new WidgetPhoneResult(WidgetPhoneStep.CodeSent, null, phoneKey.Value);
        }
        catch (InvalidOperationException ex)
        {
            return new WidgetPhoneResult(null, ex.Message, phoneKey.Value, (ex as PhoneOtpRefusedException)?.RetryAfterSeconds);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A provider timeout must not crash the circuit and blank the sheet (#6221).
            _logger.LogError(ex, "Booking widget: sending the code failed with an unexplained exception");
            return new WidgetPhoneResult(null, Unexpected, phoneKey.Value);
        }
    }

    private static async Task<(WidgetSlotTerms Terms, PublicSlotDetail? Slot)> ResolveTermsAsync(
        IServiceProvider services, string slug, Guid slotId, CancellationToken cancellationToken)
    {
        var lookup = await services.GetRequiredService<IPublicScheduleClient>()
            .GetSlotDetailAsync(slug, slotId, cancellationToken).ConfigureAwait(false);
        if (lookup.Detail is not { } slot || lookup.AlreadyStarted)
            return (new WidgetSlotTerms(WidgetBookingPath.Gone, null, false), null);

        // The pay flow is resolved by the same three inputs, asked of the same owner, as the booking page
        // (BookingPaymentFlowResolver): the widget must not hold a second opinion about when money is due.
        var payments = services.GetRequiredService<IPaymentProviderConnectionsClient>();
        var policy = await payments.GetEffectivePaymentTimingPolicyAsync(slot.TenantId.Value, slot.Owner.PractitionerActorId(), cancellationToken).ConfigureAwait(false);
        var connections = await payments.GetConnectionsAsync(slot.Owner.ToSubject(), cancellationToken).ConfigureAwait(false);
        var onlineLimitReached = await payments.IsOnlineLimitReachedAsync(slot.Owner.ToSubject(), cancellationToken).ConfigureAwait(false);
        var flow = BookingPaymentFlowResolver.Resolve(
            policy, slot.PriceKopecks is > 0, BookingPaymentFlowResolver.AnyConnectedRailCanCharge(connections), onlineLimitReached);

        var path = flow == BookingPayFlow.OnlineRequired ? WidgetBookingPath.HandOff : WidgetBookingPath.InFrame;
        return (new WidgetSlotTerms(path, slot.PriceKopecks, OffersOnlinePayment: flow == BookingPayFlow.Choice), slot);
    }
}
