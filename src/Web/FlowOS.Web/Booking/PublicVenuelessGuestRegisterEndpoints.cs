// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Identity;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Account;
using FlowOS.Web.Integrations;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Booking;

/// <summary>
/// #7319 layer 3c-2 (board <c>EventBook</c>, D52-S12) — the guest's door for a class with no studio: verifies the code the phone
/// step sent, mints (or resolves) the phone-keyed account, signs it in and books the seat through <see cref="ActorSlotBooker"/>, all in
/// one POST — the same scriptless form-and-redirect shape <c>/public/book/register</c> has, for the same reason (signing a cookie needs an
/// <c>HttpContext</c>, which an interactive circuit no longer has). The guards are that door's own and are shared, not copied: the
/// phone's standing (<see cref="PublicBookingPhoneStandingLookup"/>), the per-address budget
/// (<see cref="PublicBookingPhoneStandingRateLimiter"/>), the name split, the code verification, the outbox drain.
/// </summary>
/// <remarks>
/// A class with no studio has no tenant, no CRM client, no membership, no trial and no payment step (the page's «money» note): the seat is
/// booked for the ACTOR, exactly as the signed-in door <c>/venueless-events/{slotId}/book</c> books it. A guest who keeps or turns on
/// «Новини {teacher}» follows the teacher through the same <see cref="FollowActorHandler"/> «В обране» ends in
/// (D28). The switch is on by default (DEC-457): the edge records whether it was left on or turned on; with the switch off nothing is followed.
/// </remarks>
public static class PublicVenuelessGuestRegisterEndpoints
{
    public static WebApplication MapPublicVenuelessGuestRegisterEndpoints(this WebApplication app)
    {
        app.MapPost("/public/events/book/register", HandleRegister)
           .AllowAnonymous()
           .DisableAntiforgery()
           .RequireRateLimiting("booking-guest-register");

        return app;
    }

    private static async Task<IResult> HandleRegister(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        RoleManager<FlowOSRole> roleManager,
        SignInManager<FlowOSUser> signInManager,
        PublicBookingPhoneStandingRateLimiter standingRateLimiter,
        ActivateStudentFacetHandler activateStudent,
        VerifyPhoneVerificationCodeHandler verifyHandler,
        IPhoneClaimService phoneClaims,
        IScheduleSlotRepository slotRepo,
        IsActorSlotInstructorHandler isSlotInstructor,
        ActorSlotBooker booker,
        AdConversionRecorder adConversions,
        IPlatformConsentResolver consentResolver,
        IEventDetailClient eventDetail,
        FollowActorHandler follow,
        IConfiguration configuration,
        TimeProvider clock,
        ILoggerFactory loggerFactory,
        [Microsoft.AspNetCore.Mvc.FromForm] VenuelessGuestRegisterRequest request,
        CancellationToken cancellationToken)
    {
        var logger = loggerFactory.CreateLogger(typeof(PublicVenuelessGuestRegisterEndpoints));

        if (!AccountPhoneKey.TryCreate(request.PhoneNumber ?? string.Empty, out var phoneKey))
            return Results.Redirect(GuestFormUrl(request, "account.phone_key_invalid"));

        if (string.IsNullOrWhiteSpace(request.Code))
            return Results.Redirect(GuestFormUrl(request, "otp_code_required"));

        // The same counter the studio door and the page's own circuit call spend, so no surface buys extra budget by routing around another.
        if (!standingRateLimiter.TryAcquire(FlowOS.Web.Security.SecurityExtensions.ResolveClientIp(ctx)))
            return Results.Redirect(GuestFormUrl(request, "guest_rate_limited"));

        var standing = await PublicBookingPhoneStandingLookup.ResolveAsync(userManager, phoneKey, cancellationToken);

        var firstName = string.Empty;
        var lastName = string.Empty;
        if (standing == PublicBookingPhoneStanding.NoAccount
            && !PublicBookingGuestName.TrySplit(request.FullName, out firstName, out lastName))
            return Results.Redirect(GuestFormUrl(request, "booking.guest_name_required"));

        // Re-read here, not trusted from what the browser last saw: this is a separate request, seconds or minutes after the page's own load.
        var slot = await slotRepo.FindByIdAsync(new ScheduleSlotId(request.SlotId), cancellationToken);
        if (slot is null || !booker.CanBook(slot) || !slot.IsBookableAt(clock.GetUtcNow()))
            return Results.Redirect(BookingPageUrl(request.SlotId));

        AccountPhoneKey confirmedPhone;
        try
        {
            confirmedPhone = await verifyHandler.HandleAsync(
                new VerifyPhoneVerificationCodeCommand(phoneKey.Value, request.Code, PhoneOtpPurpose.UnauthenticatedBooking),
                cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            return Results.Redirect(GuestFormUrl(request, ex.Message, (ex as PhoneOtpRefusedException)?.AttemptsLeft));
        }

        // The code is proved; NOW the number's standing decides (DEC-365): held by two accounts, or by an email-keyed one whose owner is asked by letter.
        if (standing == PublicBookingPhoneStanding.SplitAcrossAccounts)
            return Results.Redirect(GuestFormUrl(request, "phone_split_across_accounts"));

        if (standing == PublicBookingPhoneStanding.HeldElsewhere)
        {
            var holder = await AccountPhoneConflictLookup.FindAsync(userManager, confirmedPhone, excluding: null, cancellationToken).ConfigureAwait(false);
            var claim = holder is null
                ? null
                : await phoneClaims.IssueAndSendAsync(
                    holder.AccountId, confirmedPhone, FlowOS.Web.Presentation.PublicOrigin.Resolve(configuration, ctx.Request), cancellationToken);

            return Results.Redirect(claim is { Sent: true }
                ? GuestFormUrl(request, "phone_claim_sent") + $"&guestClaimTo={Uri.EscapeDataString(claim.MaskedEmail!)}"
                : GuestFormUrl(request, "phone_held_by_another_sign_in"));
        }

        var user = await userManager.FindByNameAsync(confirmedPhone.Value);
        if (user is null && standing != PublicBookingPhoneStanding.NoAccount)
            return Results.Redirect(GuestFormUrl(request, "create_failed"));

        // #11954 — only an account made by THIS request counts as a signup; a returning number signs in and books.
        var accountCreated = user is null;
        if (user is null)
        {
            // Asked once more at the write — only a holder that appeared in between can trip it (the standing check above answered it before the code was spent).
            if (await AccountPhoneConflictLookup.FindAsync(userManager, confirmedPhone, excluding: null, cancellationToken)
                    .ConfigureAwait(false) is not null)
                return Results.Redirect(GuestFormUrl(request, "phone_held_by_another_sign_in"));

            user = FlowOSUser.CreatePlatformUser(confirmedPhone, null, AttributionCookie.Resolve(ctx));
            user.PhoneNumberConfirmed = true; // the code just verified above proved it; there is no other way to reach this line

            await user.AcceptDocumentsInForceAsync(consentResolver, clock, cancellationToken);
            var createResult = await userManager.CreateAsync(user);
            if (!createResult.Succeeded)
                return Results.Redirect(GuestFormUrl(request, "create_failed"));

            await AccountEndpoints.ProvisionStudentForNewUserAsync(
                user, $"{firstName} {lastName}", userManager, roleManager, activateStudent, cancellationToken);
            ctx.RequestServices.GetRequiredService<FlowOS.Web.Conversations.FounderWelcome>().QueueStudent(PlatformActorId.From(user.Id), personsOwnRequest: true);
        }

        await signInManager.SignInAsync(user, isPersistent: false);

        var actorId = PlatformActorId.From(user.Id);

        try
        {
            var bookerIsInstructor = await isSlotInstructor.HandleAsync(new IsActorSlotInstructorQuery(slot.Id, actorId), cancellationToken);
            // DEC-281 / #7558 — the sheet shows the consent line, so the booking records the editions in force.
            var booking = await booker.BookWithConsentAsync(slot, actorId, BookingAuthor.Person, bookerIsInstructor,
                await consentResolver.ResolveAsync(FlowOS.Modules.Booking.Domain.ValueObjects.ConsentChannel.PublicPage, clock.GetUtcNow(), cancellationToken),
                AttributionCookie.Resolve(ctx), AttributionCookie.ResolveLast(ctx), cancellationToken);

            // D28, DEC-457: the teacher is followed only when the switch was on (left on is believed only where it starts on), and never the person's own self.
            if (NewsSwitch.BasisOf(request.FollowTeacher) is { } news && (news == MarketingConsentBasis.TurnedOn || NewsSwitchDefault.ForRequest(ctx.Request)))
            {
                var model = await eventDetail.GetAsync(request.SlotId, cancellationToken);
                // A practitioner's own class names no separate leader, so the owner is the teacher the switch speaks of.
                if ((model?.InstructorActorId ?? model?.OwnerActorId) is { } teacher && teacher != actorId.Value)
                {
                    // The seat is taken: a follow the teacher refuses (a block) must not turn that into a refused booking, nor tell of the block.
                    try
                    {
                        await follow.HandleAsync(new FollowActorCommand(actorId, new PlatformActorId(teacher), LeftOn: news == MarketingConsentBasis.LeftOn), cancellationToken);
                    }
                    catch (InvalidOperationException ex)
                    {
                        logger.LogInformation(ex, "The teacher of a studio-less class was not followed after a guest booking");
                    }
                }
            }

            await PublicBookingGuestRegisterEndpoints.DrainOutboxAsync(ctx.RequestServices, logger, cancellationToken);
            await adConversions.BookedAsync(AdDoor.VisitorOf(ctx, request.AdClick), request.SlotId, booking.Id);

            return Results.Redirect(AfterSignup(ctx, $"{BookingPageUrl(request.SlotId)}?booked={booking.Id}", accountCreated));
        }
        catch (InvalidOperationException ex)
        {
            logger.LogWarning(ex, "Guest registration for a studio-less class signed the visitor in but the booking refused");
            return Results.Redirect(AfterSignup(ctx, $"{BookingPageUrl(request.SlotId)}?guestError={Uri.EscapeDataString(ex.Message)}", accountCreated));
        }
    }

    private static string AfterSignup(HttpContext ctx, string url, bool accountCreated) =>
        accountCreated ? SignupCompleteEvent.ForNewAccount(ctx, url, intent: null) : url;

    private static string BookingPageUrl(Guid slotId) => $"/events/{slotId}/book";

    private static string GuestFormUrl(VenuelessGuestRegisterRequest request, string error, int? attemptsLeft = null) =>
        BookingPageUrl(request.SlotId)
        + $"?guestPhone={Uri.EscapeDataString(request.PhoneNumber ?? string.Empty)}"
        + $"&guestName={Uri.EscapeDataString(request.FullName ?? string.Empty)}"
        + $"&guestError={Uri.EscapeDataString(error)}"
        + (attemptsLeft is { } left ? $"&guestAttemptsLeft={left}" : string.Empty)
        + $"&{NewsSwitch.QueryName}={NewsSwitch.Carried(request.FollowTeacher)}";
}

// Every member is posted, empty when unused: the [FromForm] complex-type binder 400s a form that omits one (the same reason BookingGuestRegisterRequest
// binds PaymentWay as a string). FollowTeacher is «Новини {teacher}»: "true" when turned on, "left" when left on, empty when off (NewsSwitch).
internal sealed record VenuelessGuestRegisterRequest(Guid SlotId, string? PhoneNumber, string? FullName, string? Code, string? FollowTeacher, string? AdClick = null);
