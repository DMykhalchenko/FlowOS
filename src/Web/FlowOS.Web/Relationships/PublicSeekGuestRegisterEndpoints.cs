// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Identity;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Web.Account;
using FlowOS.Web.Booking;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Relationships;

/// <summary>
/// #12147 layer 3 (board SeekForm, D52-X63; D19-R4: the phone is asked only at «Надіслати запит») — the guest's door of the «Шукаю»
/// form: verifies the code the form sent, mints (or resolves) the phone-keyed account, signs it in and sends the request, all in one POST —
/// the scriptless form-and-redirect shape of <see cref="PublicVenuelessGuestRegisterEndpoints"/>, for the same reason (a cookie needs an
/// <c>HttpContext</c>). Its guards are that door's and are shared: the phone's standing, the per-address budget, the name split, the code,
/// the claim letter for a number an e-mail account holds.
/// </summary>
public static class PublicSeekGuestRegisterEndpoints
{
    public const string Path = "/public/seek/register";

    public static WebApplication MapPublicSeekGuestRegisterEndpoints(this WebApplication app)
    {
        app.MapPost(Path, HandleRegister)
           .AllowAnonymous()
           .DisableAntiforgery()
           .RequireRateLimiting("booking-guest-register");

        return app;
    }

    private static async Task<IResult> HandleRegister(
        HttpContext ctx,
        IReleaseFlagGate releaseGate,
        UserManager<FlowOSUser> userManager,
        RoleManager<FlowOSRole> roleManager,
        SignInManager<FlowOSUser> signInManager,
        PublicBookingPhoneStandingRateLimiter standingRateLimiter,
        ActivateStudentFacetHandler activateStudent,
        VerifyPhoneVerificationCodeHandler verifyHandler,
        IPhoneClaimService phoneClaims,
        ISeekFormClient seek,
        IConfiguration configuration,
        ILoggerFactory loggerFactory,
        [Microsoft.AspNetCore.Mvc.FromForm] SeekGuestRegisterRequest request,
        CancellationToken cancellationToken)
    {
        if (!releaseGate.IsEnabled(ReleaseFlags.RelationshipsSeek))
            return Results.NotFound();

        var logger = loggerFactory.CreateLogger(typeof(PublicSeekGuestRegisterEndpoints));
        var kind = request.Kind == nameof(SeekTargetKind.Teacher) ? SeekTargetKind.Teacher : SeekTargetKind.Space;
        var state = SeekFormState.FromQuery(request.What, request.Format, request.Days, request.Parts, request.Level);

        // Re-read here, never trusted from what the browser last saw: the space or the teacher may be gone since the page loaded.
        var target = kind == SeekTargetKind.Teacher
            ? await seek.FindTeacherAsync(request.Slug ?? string.Empty, cancellationToken)
            : await seek.FindSpaceAsync(request.Slug ?? string.Empty, cancellationToken);
        if (target is null)
            return Results.NotFound();

        if (!state.IsComplete)
            return Results.Redirect(FormUrl(target, state, request, "relationships.seek_when_required"));

        if (!AccountPhoneKey.TryCreate(request.PhoneNumber ?? string.Empty, out var phoneKey))
            return Results.Redirect(FormUrl(target, state, request, "account.phone_key_invalid"));

        if (string.IsNullOrWhiteSpace(request.Code))
            return Results.Redirect(FormUrl(target, state, request, "otp_code_required"));

        // The same counter the booking doors and the form's own circuit spend, so no surface buys extra budget by routing around another.
        if (!standingRateLimiter.TryAcquire(FlowOS.Web.Security.SecurityExtensions.ResolveClientIp(ctx)))
            return Results.Redirect(FormUrl(target, state, request, "guest_rate_limited"));

        var standing = await PublicBookingPhoneStandingLookup.ResolveAsync(userManager, phoneKey, cancellationToken);

        var firstName = string.Empty;
        var lastName = string.Empty;
        if (standing == PublicBookingPhoneStanding.NoAccount
            && !PublicBookingGuestName.TrySplit(request.FullName, out firstName, out lastName))
            return Results.Redirect(FormUrl(target, state, request, "booking.guest_name_required"));

        AccountPhoneKey confirmedPhone;
        try
        {
            confirmedPhone = await verifyHandler.HandleAsync(
                new VerifyPhoneVerificationCodeCommand(phoneKey.Value, request.Code, PhoneOtpPurpose.UnauthenticatedBooking),
                cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            return Results.Redirect(FormUrl(target, state, request, ex.Message, (ex as PhoneOtpRefusedException)?.AttemptsLeft));
        }

        // The code is proved; NOW the number's standing decides (DEC-365): held by two accounts, or by an e-mail-keyed one whose owner is asked by letter.
        if (standing == PublicBookingPhoneStanding.SplitAcrossAccounts)
            return Results.Redirect(FormUrl(target, state, request, "phone_split_across_accounts"));

        if (standing == PublicBookingPhoneStanding.HeldElsewhere)
        {
            var holder = await AccountPhoneConflictLookup.FindAsync(userManager, confirmedPhone, excluding: null, cancellationToken).ConfigureAwait(false);
            var claim = holder is null
                ? null
                : await phoneClaims.IssueAndSendAsync(
                    holder.AccountId, confirmedPhone, FlowOS.Web.Presentation.PublicOrigin.Resolve(configuration, ctx.Request), cancellationToken);

            return Results.Redirect(claim is { Sent: true }
                ? FormUrl(target, state, request, "phone_claim_sent") + $"&guestClaimTo={Uri.EscapeDataString(claim.MaskedEmail!)}"
                : FormUrl(target, state, request, "phone_held_by_another_sign_in"));
        }

        var user = await userManager.FindByNameAsync(confirmedPhone.Value);
        if (user is null && standing != PublicBookingPhoneStanding.NoAccount)
            return Results.Redirect(FormUrl(target, state, request, "create_failed"));

        var accountCreated = user is null;
        if (user is null)
        {
            if (await AccountPhoneConflictLookup.FindAsync(userManager, confirmedPhone, excluding: null, cancellationToken)
                    .ConfigureAwait(false) is not null)
                return Results.Redirect(FormUrl(target, state, request, "phone_held_by_another_sign_in"));

            user = FlowOSUser.CreatePlatformUser(confirmedPhone, null, AttributionCookie.Resolve(ctx));
            user.PhoneNumberConfirmed = true; // the code just verified above proved it; there is no other way to reach this line

            var createResult = await userManager.CreateAsync(user);
            if (!createResult.Succeeded)
                return Results.Redirect(FormUrl(target, state, request, "create_failed"));

            await AccountEndpoints.ProvisionStudentForNewUserAsync(
                user, $"{firstName} {lastName}", userManager, roleManager, activateStudent, cancellationToken);
            ctx.RequestServices.GetRequiredService<FlowOS.Web.Conversations.FounderWelcome>().QueueStudent(PlatformActorId.From(user.Id), personsOwnRequest: true);
        }

        await signInManager.SignInAsync(user, isPersistent: false);

        try
        {
            var id = await seek.SendAsync(PlatformActorId.From(user.Id), target, state, cancellationToken);
            return Results.Redirect(AfterSignup(ctx, $"{target.Path}?sent={id}", accountCreated));
        }
        catch (InvalidOperationException ex)
        {
            // Signed in by now: the page shows the refusal (the limit of five, an unreachable teacher) to a viewer who can resend from it.
            logger.LogWarning(ex, "Guest seek registration signed the visitor in but the request refused");
            return Results.Redirect(AfterSignup(ctx, SeekFormState.AppendTo(target.Path, [.. state.ToQuery(), new("seekError", ex.Message)]), accountCreated));
        }
    }

    private static string AfterSignup(HttpContext ctx, string url, bool accountCreated) =>
        accountCreated ? SignupCompleteEvent.ForNewAccount(ctx, url, intent: null) : url;

    private static string FormUrl(SeekFormTarget target, SeekFormState state, SeekGuestRegisterRequest request, string error, int? attemptsLeft = null)
    {
        List<KeyValuePair<string, string>> query =
        [
            .. state.ToQuery(),
            new("guestPhone", request.PhoneNumber ?? string.Empty),
            new("guestName", request.FullName ?? string.Empty),
            new("guestError", error),
        ];
        if (attemptsLeft is { } left)
            query.Add(new("guestAttemptsLeft", left.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        return SeekFormState.AppendTo(target.Path, query);
    }
}
