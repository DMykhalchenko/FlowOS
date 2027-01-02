// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Identity;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Account;
using FlowOS.Web.Integrations;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Identity;
using ClientOrigin = FlowOS.Modules.CRM.Domain.ValueObjects.ClientOrigin;
using MarketingConsentBasis = FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentBasis;
using MarketingConsentChannel = FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentChannel;
using MarketingConsentWording = FlowOS.Modules.CRM.Domain.ValueObjects.MarketingConsentWording;

namespace FlowOS.Web.Booking;

/// <summary>
/// #6215 — the checkbox-ON branch of the unauthenticated booking form (#6211): verifies the OTP #6214
/// minted, mints (or resolves) a real sign-in-capable account and a linked CRM Client for it (#6213), and
/// creates the Booking, all in one POST. A real, scriptless form+redirect door — the SAME shape
/// <c>AccountEndpoints.HandlePhoneDoorConfirm</c> already uses to create a phone-keyed account and sign
/// it in — not a JSON API BookingPage.razor's interactive circuit calls, because signing a cookie needs
/// <c>HttpContext</c>, and a Blazor Server circuit no longer has one once it goes interactive (see
/// <c>ReadAttributionAsync</c>'s own comment on <c>BookingPage.razor</c> for the same constraint hitting
/// the attribution cookie).
/// </summary>
/// <remarks>
/// Deliberately does NOT attempt online payment here. On success it redirects to
/// <c>/s/{Slug}/book/{SlotId}?booked={id}</c> — the visitor is now signed in, and that reload re-enters
/// <c>BookingPage.OnParametersSetAsync</c>'s existing <c>OwnsBookingAsync</c>/<c>TryResumeOwedPaymentAsync</c>
/// path (#2982/#3637), which resumes a booking with money owed into <c>PayRedirect</c> on load.
/// Re-deriving that here would be a second, divergence-prone copy of logic this door does not need to own.
///
/// #6354 — until then this paragraph described a path that never ran: <c>?booked=</c> is also the
/// return-from-checkout marker, and the page's Returned branch answered it before the resume was reached,
/// so every priced booking through this door was told «Оплату не завершено» without being offered payment.
/// The page now resumes when no payment row exists; this door's only share is the inline outbox drain below,
/// so the order the resume asks about exists by the time the redirect lands.
///
/// The checkbox-OFF branch (an unlinked, CRM-only Client, #6213) needs none of this — no account, no
/// cookie — and stays fully interactive inside <c>BookingPage.razor</c> itself.
/// </remarks>
public static class PublicBookingGuestRegisterEndpoints
{
    public static WebApplication MapPublicBookingGuestRegisterEndpoints(this WebApplication app)
    {
        app.MapPost("/public/book/register", HandleRegister)
           .AllowAnonymous()
           .DisableAntiforgery()
           .RequireRateLimiting("booking-guest-register");

        return app;
    }

    private static async Task<IResult> HandleRegister(
        HttpContext ctx,
        IPublicScheduleClient schedule,
        UserManager<FlowOSUser> userManager,
        RoleManager<FlowOSRole> roleManager,
        SignInManager<FlowOSUser> signInManager,
        PublicBookingPhoneStandingRateLimiter standingRateLimiter,
        ActivateStudentFacetHandler activateStudent,
        VerifyPhoneVerificationCodeHandler verifyHandler,
        ResolveOrCreateLinkedClientHandler resolveLinkedClient,
        ILinkedClientCommandLookup linkedClientCommand,
        CreateBookingHandler bookingHandler,
        FlowOS.Modules.Booking.Application.Queries.IBookingRepository bookings,
        IPlatformConsentResolver consentResolver,
        GiveMarketingConsentHandler giveMarketingConsent,
        TimeProvider timeProvider,
        ITenantStatusQuery tenantStatus,
        IsActorSlotInstructorHandler isSlotInstructor,
        UsableMembershipLookup usableMembership,
        TrialEligibilityLookup trialEligibility,
        IPhoneClaimService phoneClaims,
        IScheduleSlotRepository slotRepo,
        ActorSlotBooker actorBooker,
        AdConversionRecorder adConversions,
        IConfiguration configuration,
        ILoggerFactory loggerFactory,
        [Microsoft.AspNetCore.Mvc.FromForm] BookingGuestRegisterRequest request,
        CancellationToken cancellationToken)
    {
        var logger = loggerFactory.CreateLogger(typeof(PublicBookingGuestRegisterEndpoints));

        if (!AccountPhoneKey.TryCreate(request.PhoneNumber ?? string.Empty, out var phoneKey))
            return Results.Redirect(GuestFormUrl(request, "account.phone_key_invalid"));

        if (string.IsNullOrWhiteSpace(request.Code))
            return Results.Redirect(GuestFormUrl(request, "otp_code_required"));

        // #6246 — the standing question itself is free to ask, unlike this door's own booking-guest-register
        // policy which only bounds a completed POST; a probe with a bogus/empty code never reaches that cost
        // and could otherwise enumerate accounts for as long as this endpoint stays up. Same counter the
        // circuit call below spends, so neither surface buys extra budget by routing around the other.
        if (!standingRateLimiter.TryAcquire(FlowOS.Web.Security.SecurityExtensions.ResolveClientIp(ctx)))
            return Results.Redirect(GuestFormUrl(request, "guest_rate_limited"));

        // The standing is asked BEFORE the code is verified only to know whether a NAME is needed (a sign-in carries none). A number held by an email-keyed
        // account, or by two accounts, is no longer refused here (flowos-ops#2085 did that, before the code): DEC-365 (#7378) moves both answers to AFTER the code,
        // exactly as the main door has always answered, so neither door tells anyone who has not proved the phone that an email account holds it.
        var standing = await PublicBookingPhoneStandingLookup.ResolveAsync(userManager, phoneKey, cancellationToken);

        // A name is needed only to CREATE an account — a sign-in carries none, and the form sends none.
        var firstName = string.Empty;
        var lastName = string.Empty;
        if (standing == PublicBookingPhoneStanding.NoAccount
            && !PublicBookingGuestName.TrySplit(request.FullName, out firstName, out lastName))
            return Results.Redirect(GuestFormUrl(request, "booking.guest_name_required"));

        // #6212 — the slot facts CreateBookingCommand needs, re-read here rather than trusted from
        // whatever the visitor's browser last saw: this is a SEPARATE request from the page's own load,
        // seconds or minutes later, and the class may have filled, closed or started in between.
        var lookup = await schedule.GetSlotDetailAsync(request.Slug, request.SlotId, cancellationToken);
        if (lookup.Detail is null || lookup.AlreadyStarted)
            return Results.Redirect(BookingPageUrl(request.Slug, request.SlotId));

        var slot = lookup.Detail;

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

        // DEC-365 — the code is proved; NOW the number's standing decides. Held by an email-keyed account: its owner is asked by letter, and this door says only
        // that one was sent (or, with nothing to send it to, the old refusal). Held by two accounts: the old refusal, no letter can choose between them.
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

        var email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email!.Trim();
        var displayName = $"{firstName} {lastName}";

        var user = await userManager.FindByNameAsync(confirmedPhone.Value);
        if (user is null && standing != PublicBookingPhoneStanding.NoAccount)
        {
            // The keyed account resolved above is gone (deleted mid-flow). There is no name to create a
            // replacement with, and minting one unasked is not what this visitor came to do.
            return Results.Redirect(GuestFormUrl(request, "create_failed"));
        }

        if (user is null)
        {
            // The #5403/#5552 conflict question was answered by the standing check above, BEFORE the code
            // was spent — that is the answer a visitor sees. Asked once more here, at the write, because
            // this is the line that would mint a second holder: only a holder appearing in between can
            // trip it. A keyed account created in between (two tabs) is refused by Identity's unique
            // NormalizedUserName in CreateAsync below instead.
            if (await AccountPhoneConflictLookup.FindAsync(userManager, confirmedPhone, excluding: null, cancellationToken)
                    .ConfigureAwait(false) is not null)
                return Results.Redirect(GuestFormUrl(request, "phone_held_by_another_sign_in"));

            user = FlowOSUser.CreatePlatformUser(confirmedPhone, email, AttributionCookie.Resolve(ctx));
            // TRUE — the code just verified above proved it; there is no other way to reach this line.
            user.PhoneNumberConfirmed = true;
            if (email is not null)
                user.EmailConfirmed = false; // #4787's own gate — an escape via verified phone, not a free email confirm.

            await user.AcceptDocumentsInForceAsync(consentResolver, timeProvider, cancellationToken);
            var createResult = await userManager.CreateAsync(user);
            if (!createResult.Succeeded)
                return Results.Redirect(GuestFormUrl(request, "create_failed"));

            await AccountEndpoints.ProvisionStudentForNewUserAsync(
                user, displayName, userManager, roleManager, activateStudent, cancellationToken);
            ctx.RequestServices.GetRequiredService<FlowOS.Web.Conversations.FounderWelcome>().QueueStudent(PlatformActorId.From(user.Id), personsOwnRequest: true);
        }

        await signInManager.SignInAsync(user, isPersistent: false);

        var actorId = PlatformActorId.From(user.Id);

        // #7480 — a guest on a practitioner's class in this studio's hall gets the account above (it is made in this door, before any
        // booking) and is then booked by the practitioner's route: no studio CRM client is linked, and the studio's membership, trial and
        // price-way choices do not apply to a class the studio does not own (§9 Q3).
        var ownedSlot = await slotRepo.FindAsync(new ScheduleSlotId(request.SlotId), slot.TenantId, cancellationToken);
        if (ownedSlot is not null && actorBooker.CanBook(ownedSlot))
        {
            try
            {
                var bookerIsInstructor = await isSlotInstructor.HandleAsync(
                    new IsActorSlotInstructorQuery(ownedSlot.Id, actorId), cancellationToken);
                // DEC-281 / #7558 — the guest sheet of a teacher's class shows the consent line too.
                var actorBooking = await actorBooker.BookWithConsentAsync(ownedSlot, actorId, BookingAuthor.Person, bookerIsInstructor,
                    await consentResolver.ResolveAsync(ConsentChannel.PublicPage, timeProvider.GetUtcNow(), cancellationToken),
                    AttributionCookie.Resolve(ctx), AttributionCookie.ResolveLast(ctx), cancellationToken, request.StudentNote);

                await DrainOutboxAsync(ctx.RequestServices, logger, cancellationToken);
                await adConversions.BookedAsync(AdDoor.VisitorOf(ctx, request.AdClick), request.SlotId, actorBooking.Id);

                return Results.Redirect($"{BookingPageUrl(request.Slug, request.SlotId)}?booked={actorBooking.Id}");
            }
            catch (InvalidOperationException ex)
            {
                logger.LogWarning(ex, "Guest booking registration signed the visitor in but the practitioner's booking refused");
                return Results.Redirect($"{BookingPageUrl(request.Slug, request.SlotId)}?guestError={Uri.EscapeDataString(ex.Message)}");
            }
        }

        var linkCommand = await linkedClientCommand.ForAsync(slot.TenantId, actorId, ClientOrigin.Booking, cancellationToken);
        var crmClientId = await resolveLinkedClient.HandleAsync(linkCommand, cancellationToken);

        // #11911 — the number may already key an account that holds this very class (a second visit from a signed-out browser). The way
        // chosen below would answer for such a person with «the trial right is gone» (?priceChanged=1) — a different fact, shown on a bare form.
        // Say the true one: the class is already booked. The visitor is signed in by here, so the page states it from what it can see.
        if (await bookings.HasActiveBookingForSlotByClientAsync(
                slot.TenantId, new ClientId(crmClientId.Value), new SlotId(request.SlotId), cancellationToken))
        {
            return Results.Redirect(
                $"{BookingPageUrl(request.Slug, request.SlotId)}?guestError={Uri.EscapeDataString(DomainErrorCodes.Booking.DuplicateActiveBooking)}");
        }

        // DEC-281 item 2, DEC-457 — «Новини простору» is its own permission, on unless the guest switched it off; it sits on the studio's Client, so a practitioner's class (handled above,
        // no Client) never gets here. «Left on» is believed only where the switch starts on: a form rendered elsewhere cannot subscribe this visitor.
        var newsBasis = NewsSwitch.BasisOf(request.MarketingNews);
        if (newsBasis == MarketingConsentBasis.LeftOn && !NewsSwitchDefault.ForRequest(ctx.Request))
            newsBasis = null;
        if (newsBasis is { } basis)
            await giveMarketingConsent.HandleAsync(new GiveMarketingConsentCommand(
                slot.TenantId, crmClientId, MarketingConsentWording.CurrentVersion, MarketingConsentChannel.PublicPage, basis), cancellationToken);

        try
        {
            // #7408 — the chosen way decides what is booked; the lookups now VALIDATE the guest's pick rather
            // than auto-picking the cheapest outcome they qualify for. A SignIn carries no way (PaymentWay null)
            // and keeps the prior auto-resolve. Two ways can end WITHOUT a booking — and the account is already
            // signed in by here, so each lands the visitor authenticated: FirstFree with the trial right gone →
            // the full price on Ready (?priceChanged=1, DEC-240 item 3); Membership with no usable plan → the
            // studio's plans (owner, 2026-10-18). Kept INSIDE this try so an InvalidOperationException from a
            // lookup lands the same graceful guestError redirect the booking's own refusal does (code review
            // #7408); the domain re-guards an unentitled trial regardless (Booking.Create).
            bool trialRequested = false, hasPriorInDiscipline = false, trialDiscounted = false;

            // The chosen way arrives as a string (see BookingGuestRegisterRequest). Empty/absent/unparsed → null,
            // which the switch's default case reads as a SignIn's auto-resolve.
            var paymentWay = Enum.TryParse<PaymentChoice>(request.PaymentWay, ignoreCase: false, out var pickedWay)
                ? (PaymentChoice?)pickedWay
                : null;

            // #7408 / review — the usable membership is read ONCE here for every way EXCEPT an explicit
            // «безкоштовно» trial, which overrides a membership (owner, 2026-10-18). «Разово» draws on it too,
            // so a member who already has coverage is never charged (mirrors the signed-in Ready flow #4022);
            // null → pay-per-class. Read inside this try so a lookup refusal lands the graceful guestError
            // redirect the booking's own InvalidOperationException does.
            Guid? membershipId = paymentWay == PaymentChoice.FirstFree
                ? null
                : await usableMembership.FindForAsync(slot.TenantId, crmClientId.Value, request.SlotId, cancellationToken);

            switch (paymentWay)
            {
                case PaymentChoice.Single:
                    break; // «Разово»: the membership above covers if present, otherwise pay-per-class.

                case PaymentChoice.Membership:
                    // No usable plan to draw on → the studio's plans, no booking (owner, 2026-10-18), with the line that says so (#8043).
                    if (membershipId is null)
                        return Results.Redirect(StudioPlansHandoffUrl(request.Slug));
                    break;

                case PaymentChoice.FirstFree:
                    {
                        // An explicit trial request: a lapsed right reconciles to the full price on Ready rather
                        // than booking at it (?priceChanged=1), and a membership does not override the pick here.
                        var firstFreeTrial = await trialEligibility.ResolveAsync(
                            slot.TenantId, crmClientId.Value, request.SlotId, slot.Discipline, slot.PriceKopecks, slot.EventType, cancellationToken);
                        if (!firstFreeTrial.TrialApplies)
                            return Results.Redirect($"{BookingPageUrl(request.Slug, request.SlotId)}?priceChanged=1");
                        (trialRequested, hasPriorInDiscipline, trialDiscounted) =
                            (true, firstFreeTrial.HasPriorInDiscipline, firstFreeTrial.IsDiscounted);
                        break;
                    }

                default: // null — a SignIn (existing account): auto-resolve the trial (membership read above).
                    {
                        var autoTrial = await trialEligibility.ResolveAsync(
                            slot.TenantId, crmClientId.Value, request.SlotId, slot.Discipline, slot.PriceKopecks, slot.EventType, cancellationToken);
                        // #9277 — the form this visitor signed in from showed the class's own price, and a sign-in names no
                        // payment way. A discounted first class is a DIFFERENT charge from the one shown, so it is not booked
                        // here on the visitor's silence: the signed-in page shows the price and the ways, and asks.
                        if (autoTrial is { TrialApplies: true, IsDiscounted: true })
                            return Results.Redirect($"{BookingPageUrl(request.Slug, request.SlotId)}?priceChanged=1");
                        (trialRequested, hasPriorInDiscipline, trialDiscounted) =
                            (autoTrial.TrialApplies, autoTrial.HasPriorInDiscipline, autoTrial.IsDiscounted);
                        break;
                    }
            }

            // #12199 — what the guest chose and what it resolved to, so «why did she pay the full price» is answered from the log.
            // No phone, no name: the slot and the account id say whose booking it was.
            logger.LogInformation(
                "Guest booking on slot {SlotId} by {ActorId}: payment way {PaymentWay}, trial {TrialRequested} (discounted {TrialDiscounted}), membership {HasMembership}",
                request.SlotId, actorId.Value, paymentWay?.ToString() ?? "auto", trialRequested, trialDiscounted, membershipId is not null);

            var suspended = await tenantStatus.GetStatusAsync(slot.TenantId, cancellationToken) == TenantStatus.Suspended;
            var bookerIsSlotInstructor = await isSlotInstructor.HandleAsync(
                new IsActorSlotInstructorQuery(new ScheduleSlotId(request.SlotId), actorId), cancellationToken);

            var booking = await bookingHandler.HandleAsync(new CreateBookingCommand(
                slot.TenantId, new ClientId(crmClientId.Value), new SlotId(request.SlotId),
                slot.Capacity, suspended, bookerIsSlotInstructor, slot.StartUtc,
                SlotStatusIsBookingOpen: true,
                SlotIsConfidential: slot.Confidential,
                StudentNote: request.StudentNote,
                BookedThrough: FlowOS.Modules.Booking.Domain.ValueObjects.BookedThrough.PublicPage,
                MembershipId: membershipId,
                // #7256 — this door is a plain HTTP POST with no JS interop, so it reads the first-touch value
                // from the cookie attribution.js mirrors it into, as the account it just created did above.
                Attribution: AttributionCookie.Resolve(ctx),
                LastTouch: AttributionCookie.ResolveLast(ctx),
                // #7408 — the three trial facts below come from the chosen way resolved above, not an
                // unconditional auto-resolve.
                TrialRequested: trialRequested,
                SlotIsRegularClass: TrialEligibilityLookup.IsRegularClass(slot.EventType),
                HasPriorConfirmedBookingInDiscipline: hasPriorInDiscipline,
                TrialIsDiscounted: trialDiscounted,
                SlotFormat: AttendanceModeDefaults.Parse(slot.Format),
                AttendanceMode: AttendanceModeDefaults.For(AttendanceModeDefaults.Parse(slot.Format)),
                // DEC-281 — consent by the act of booking, at the public page: the platform terms and policy in force now.
                Consent: await consentResolver.ResolveAsync(ConsentChannel.PublicPage, timeProvider.GetUtcNow(), cancellationToken))
            { Author = BookingAuthor.Person }, cancellationToken);

            await DrainOutboxAsync(ctx.RequestServices, logger, cancellationToken);
            await adConversions.BookedAsync(AdDoor.VisitorOf(ctx, request.AdClick), request.SlotId, booking.Id);

            return Results.Redirect($"{BookingPageUrl(request.Slug, request.SlotId)}?booked={booking.Id}");
        }
        catch (InvalidOperationException ex)
        {
            logger.LogWarning(ex, "Guest booking registration signed the visitor in but the booking itself refused");
            // The account exists and the visitor IS signed in — land them back on the (now authenticated)
            // page WITH the reason. Until #7268 the redirect carried none: the visitor got the ordinary form
            // and learned why only by pressing Confirm into the same refusal. The page states what it can
            // see for itself (already booked, teaches this class) and shows this key for the rest.
            return Results.Redirect($"{BookingPageUrl(request.Slug, request.SlotId)}?guestError={Uri.EscapeDataString(ex.Message)}");
        }
    }

    // #6354 — the booking's order is provisioned by the BookingConfirmed outbox event, and the redirect below
    // lands before the background worker's next tick: the page would then read "no order, nothing owed" and
    // skip the checkout. Same inline courtesy, and the same batch size, as EventDetailClient.RegisterAsync and
    // SelfServiceBookingCheckout (see the former for why the batch is global); never fails the booking. A fresh
    // child scope, as both of those take: the request scope's DbContexts already carry the booking's writes, and
    // a handler failing its SaveChanges would otherwise leave its tracked rows in them.
    internal static async Task DrainOutboxAsync(IServiceProvider services, ILogger logger, CancellationToken cancellationToken)
    {
        await using var scope = services.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
        var drainer = scope.ServiceProvider.GetService<OutboxDrainer>();
        if (drainer is null)
            return;

        try
        {
            await drainer.DrainAsync(100, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Inline outbox drain after a guest booking failed; the background worker will retry.");
        }
    }

    private static string BookingPageUrl(string slug, Guid slotId) => $"/s/{Uri.EscapeDataString(slug)}/book/{slotId}";

    // #7408 — «Абонемент» with no usable membership hands off here (the studio's public home lists its plans);
    // no class booking is created (owner, 2026-10-18).
    private static string StudioHomeUrl(string slug) => $"/s/{Uri.EscapeDataString(slug)}";

    // `sheet` opens the plans sheet on a phone and `tab` the plans tab at 1440: both frames of the page are drawn together.
    private static string StudioPlansHandoffUrl(string slug) => $"{StudioHomeUrl(slug)}?sheet=plans&tab=plans&handoff=1";

    private static string GuestFormUrl(BookingGuestRegisterRequest request, string error, int? attemptsLeft = null)
    {
        var url = BookingPageUrl(request.Slug, request.SlotId)
            + $"?guestPhone={Uri.EscapeDataString(request.PhoneNumber ?? string.Empty)}"
            + $"&guestName={Uri.EscapeDataString(request.FullName ?? string.Empty)}"
            + $"&guestError={Uri.EscapeDataString(error)}"
            + $"&{NewsSwitch.QueryName}={NewsSwitch.Carried(request.MarketingNews)}";
        if (attemptsLeft is { } left)
            url += $"&guestAttemptsLeft={left}";
        if (!string.IsNullOrWhiteSpace(request.Email))
            url += $"&guestEmail={Uri.EscapeDataString(request.Email)}";
        return url;
    }
}

internal sealed record BookingGuestRegisterRequest(
    string Slug, Guid SlotId, string? PhoneNumber, string? FullName, string? Email, string? Code,
    // #7408 — the payment WAY the guest picked on Phase 1b (`NoAccount` only), bound as a STRING and parsed to
    // PaymentChoice in the door. It must be a string, not PaymentChoice?: the [FromForm] complex-type binder
    // 400s a form that OMITS any member (proven by the FullName field, which is posted empty for the same
    // reason, and by BookingGuestRegisterDoorTests), so every POST — a SignIn included — has to send this
    // field. A string sends and binds empty cleanly ("Email" does); a nullable enum given "" is not a shape
    // this binder was confirmed to accept. The form posts the enum name ("FirstFree"/"Single"/"Membership")
    // or empty for a SignIn; empty/absent/unparsed all mean null → the door's prior auto-resolve.
    string? PaymentWay = null,
    // DEC-281 item 2, DEC-457 — «Новини простору»: "true" when the guest turned it on, "left" when they left it on, empty when off (NewsSwitch). A string for the same binder reason as PaymentWay.
    string? MarketingNews = null,
    // #7789 — the note for the leader of the class. POST body only: a refusal redirect does not carry it back, so that no URL (and no log of one) holds a person's own words.
    string? Note = null,
    // #13976 — whose Meta ad brought the guest and the click (AdDoor); empty for everybody else. A string for the same binder reason as PaymentWay.
    string? AdClick = null)
{
    // A form posts a line break as CR LF, the field on the page counts it as one.
    public string? StudentNote => Note?.ReplaceLineEndings("\n");
}
