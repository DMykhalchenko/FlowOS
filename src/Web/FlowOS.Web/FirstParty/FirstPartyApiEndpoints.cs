// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net.Http.Headers;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Web.Booking;
using FlowOS.Web.DeveloperPlatform;
using FlowOS.Web.Feed;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Security;
using FlowOS.Web.Shell;
using FlowOS.Web.Student;

namespace FlowOS.Web.FirstParty;

// ADR-0032 §6 / #11867: what the native shell asks of the host as the signed-in person. Every route is anonymous to the cookie pipeline and takes its person
// from the bearer token alone (fos_ft_…); no route reads a person from its path, query or body.
public static class FirstPartyApiEndpoints
{
    private const int RetryAfterSeconds = 60;

    public static WebApplication MapFirstPartyApiEndpoints(this WebApplication app)
    {
        app.MapGet("/api/me", ReadMeAsync).AllowAnonymous();
        app.MapGet("/api/me/person", ReadPersonAsync).AllowAnonymous();
        app.MapGet("/api/me/devices", ListDevicesAsync).AllowAnonymous();
        app.MapDelete("/api/me/devices/{id:guid}", EndDeviceAsync).AllowAnonymous();
        app.MapGet("/api/me/bookings", ListBookingsAsync).AllowAnonymous();
        app.MapGet("/api/me/bookings/history", ListBookingHistoryAsync).AllowAnonymous();
        app.MapPost("/api/me/bookings", BookAsync).AllowAnonymous().DisableAntiforgery();
        app.MapDelete("/api/me/bookings/{id:guid}", CancelBookingAsync).AllowAnonymous();
        app.MapGet("/api/me/next-class", ReadNextClassAsync).AllowAnonymous();
        app.MapDelete("/api/me/next-class/{afterSlotId:guid}", HideNextClassAsync).AllowAnonymous();
        app.MapGet("/api/me/classes/{slotId:guid}", ReadOpenClassAsync).AllowAnonymous();
        app.MapGet("/api/me/classes/{slotId:guid}/booking", ReadBookedClassAsync).AllowAnonymous();
        app.MapPost("/api/me/classes/{slotId:guid}/queue", JoinQueueAsync).AllowAnonymous().DisableAntiforgery();
        app.MapDelete("/api/me/queue/{entryId:guid}", LeaveQueueAsync).AllowAnonymous();
        app.MapDelete("/api/me/classes/{slotId:guid}/offer/{entryId:guid}", DeclineOfferAsync).AllowAnonymous();
        FirstPartyBookedClassEndpoints.Map(app);
        app.MapGet("/api/me/classes/{slotId:guid}/family", ReadFamilyAsync).AllowAnonymous();
        app.MapPost("/api/me/classes/{slotId:guid}/family", BookFamilyAsync).AllowAnonymous().DisableAntiforgery();
        app.MapDelete("/api/me/classes/{slotId:guid}/family/{bookingId:guid}", CancelFamilyAsync).AllowAnonymous();
        app.MapGet("/api/me/studios/{slug}/classes", ListStudioClassesAsync).AllowAnonymous();
        app.MapGet("/api/me/actions", ListActionsAsync).AllowAnonymous();
        app.MapGet("/api/me/calendar", ReadCalendarAsync).AllowAnonymous();
        app.MapGet("/api/me/calendar/followed", ListFollowedClassesAsync).AllowAnonymous();
        app.MapGet("/api/me/reflections/{occurrenceId:guid}", ReadReflectionAsync).AllowAnonymous();
        app.MapPost("/api/me/reflections/{occurrenceId:guid}/presence", ConfirmPresenceAsync).AllowAnonymous().DisableAntiforgery();
        app.MapPost("/api/me/reflections/{occurrenceId:guid}/signals", IssueTrustSignalAsync).AllowAnonymous().DisableAntiforgery();
        app.MapPost("/api/me/reflections/{occurrenceId:guid}/finish", FinishReflectionAsync).AllowAnonymous().DisableAntiforgery();
        app.MapGet("/api/me/reflections/{occurrenceId:guid}/credit", ReadClassCreditAsync).AllowAnonymous();
        app.MapGet("/api/me/events", ListEventsAsync).AllowAnonymous();
        app.MapGet("/api/me/events/unread", CountNewEventsAsync).AllowAnonymous();
        app.MapPost("/api/me/events/read", ReadAllEventsAsync).AllowAnonymous().DisableAntiforgery();
        app.MapPost("/api/me/events/{id:guid}/read", ReadEventAsync).AllowAnonymous().DisableAntiforgery();
        app.MapDelete("/api/me/events/{id:guid}", HideEventAsync).AllowAnonymous();
        app.MapPut("/api/me/push-token", RegisterPushTokenAsync).AllowAnonymous().DisableAntiforgery();
        app.MapDelete("/api/me/push-token", RemovePushTokenAsync).AllowAnonymous();
        FirstPartyConversationEndpoints.Map(app);
        FirstPartySettingsEndpoints.Map(app);
        FirstPartySecurityEndpoints.Map(app);
        FirstPartyPrivacyEndpoints.Map(app);
        FirstPartyWhatsNewEndpoints.Map(app);
        FirstPartyHelpEndpoints.Map(app);
        FirstPartyMenuEndpoints.Map(app);
        FirstPartyPaymentEndpoints.Map(app);
        FirstPartyMembershipEndpoints.Map(app);
        FirstPartyPlanOfferEndpoints.Map(app);
        FirstPartyTeacherGiftEndpoints.Map(app);
        FirstPartyLearningPlanOfferEndpoints.Map(app);
        FirstPartyShopEndpoints.Map(app);
        FirstPartyGiftEndpoints.Map(app);
        FirstPartyMembershipInviteEndpoints.Map(app);
        FirstPartyInvitationEndpoints.Map(app);
        FirstPartyPlanEndpoints.Map(app);
        FirstPartyTeacherEndpoints.Map(app);
        FirstPartyCatalogueEndpoints.Map(app);
        FirstPartyClassesEndpoints.Map(app);
        FirstPartyDisciplineEndpoints.Map(app);
        FirstPartySeekEndpoints.Map(app);
        FirstPartyFeedbackEndpoints.Map(app);
        return app;
    }

    private static async Task<IResult> ReadMeAsync(HttpContext http, ResolveFirstPartyCallerHandler callers, IReleaseFlagGate release, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : Results.Json(new Dictionary<string, object>
        {
            ["actor_id"] = caller.ActorId.Value,
            ["device_id"] = caller.SessionId,
            // ADR-0031 (#14130): the app keeps the schedule on the phone under the flag of the site.
            ["saved_schedule"] = release.IsEnabled(ReleaseFlags.PwaOfflineSnapshot),
        });
    }

    // The card «я» of the shell (#13842): the caller's own name, photo and address, never another person's.
    private static async Task<IResult> ReadPersonAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IPersonFactsReader people, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : Results.Json(await people.ReadAsync(caller.ActorId, http.RequestAborted), FirstPartyJson.Options);
    }

    private static async Task<IResult> ListDevicesAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, MyDevicesHandler devices, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        var list = await devices.ListAsync(caller, http.RequestAborted);
        return Results.Json(list.Select(d => new Dictionary<string, object>
        {
            ["id"] = d.Id,
            ["label"] = d.Label,
            ["granted_at"] = d.GrantedAt,
            ["last_used_at"] = d.LastUsedAt,
            ["this_device"] = d.IsThisDevice,
        }));
    }

    private static async Task<IResult> EndDeviceAsync(
        Guid id, HttpContext http, ResolveFirstPartyCallerHandler callers, MyDevicesHandler devices, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        return await devices.EndAsync(caller, id, http.RequestAborted) ? Results.NoContent() : Refused("not_found", StatusCodes.Status404NotFound);
    }

    // #13817 — with the payment state of each, so the app's row can say «Оплатіть до …» as the web feed does. The history stays without it: nothing there asks for money.
    private static async Task<IResult> ListBookingsAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IStudentBookingClient bookings, IBookingPaymentMarkClient payments, PublicApiLimits ipLimits,
        FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        var upcoming = await bookings.GetUpcomingBookingsAsync(caller.ActorId, http.RequestAborted);
        var read = await payments.ReadManyAsync([.. upcoming.Select(b => (new TenantId(b.TenantId), b.BookingId, b.MembershipId.HasValue))], http.RequestAborted);
        return Results.Json(upcoming.Select(b => b with { Payment = read.FactsFor(b.BookingId) }), FirstPartyJson.Options);
    }

    private static async Task<IResult> ListBookingHistoryAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IStudentBookingClient bookings, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        return Results.Json(await bookings.GetBookingHistoryAsync(caller.ActorId, http.RequestAborted), FirstPartyJson.Options);
    }

    // The schedule of ONE studio by its slug, as the public page reads it: a window of at most 31 days, two weeks from now by default.
    private static async Task<IResult> ListStudioClassesAsync(
        string slug, DateTimeOffset? from, DateTimeOffset? to, HttpContext http, ResolveFirstPartyCallerHandler callers,
        IPublicScheduleClient schedule, PublicApiLimits ipLimits, FirstPartyLimits limits, TimeProvider clock)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        var start = from ?? clock.GetUtcNow();
        var end = to ?? start.AddDays(14);
        if (end <= start || end - start > TimeSpan.FromDays(31))
            return Refused("invalid_request", StatusCodes.Status400BadRequest);

        var (studio, slots, trial) = await schedule.GetPublicCalendarAsync(slug, start, end, http.RequestAborted);
        return studio is null
            ? Refused("not_found", StatusCodes.Status404NotFound)
            : Results.Json(new FirstPartyCalendar(studio, slots, trial), FirstPartyJson.Options);
    }

    // The shell books through the web's own door (RegisterAsync), as the token's person. It never pays: a class with money owed is booked and held, and the
    // answer says payment_due so the person finishes the payment on the web page. «PayNow» is therefore not offered.
    private static async Task<IResult> BookAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IEventDetailClient events, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        BookRequest? request;
        try
        {
            request = await http.Request.ReadFromJsonAsync<BookRequest>(http.RequestAborted);
        }
        catch (System.Text.Json.JsonException)
        {
            request = null;
        }

        if (request is null || request.SlotId == Guid.Empty || request.Attendance is not (null or nameof(AttendanceMode.InPerson) or nameof(AttendanceMode.Online)))
            return Refused("invalid_request", StatusCodes.Status400BadRequest);

        AttendanceMode? attendance = request.Attendance is null ? null : Enum.Parse<AttendanceMode>(request.Attendance);
        var outcome = await events.RegisterAsync(request.SlotId, caller.ActorId, BookingPayTiming.PayAfter, attendance, http.RequestAborted);
        // #14071 — pressed again after an answer that was lost: the seat is already theirs, and that is what they are told.
        if (outcome == RegisterOutcome.Failed && await events.GetMyBookingIdAsync(request.SlotId, caller.ActorId, http.RequestAborted) is { } held)
            outcome = await events.GetBookingPaymentStateAsync(request.SlotId, held, http.RequestAborted) is { OwesPayment: true } ? RegisterOutcome.BookedPaymentDue : RegisterOutcome.Booked;

        // #14073 — «Взяти місце» is this booking: the seat held for the person is answered by it, or the same seat would be handed on when the time runs out.
        if (outcome is RegisterOutcome.Booked or RegisterOutcome.BookedPaymentDue
            && await events.GetMyOfferAsync(request.SlotId, caller.ActorId, http.RequestAborted) is { } offer)
            await events.AcceptMyOfferAsync(request.SlotId, offer.EntryId, caller.ActorId, http.RequestAborted);

        return outcome switch
        {
            RegisterOutcome.Booked => Results.Json(new Dictionary<string, object> { ["status"] = "booked", ["payment_due"] = false }, statusCode: StatusCodes.Status201Created),
            RegisterOutcome.BookedPaymentDue => Results.Json(new Dictionary<string, object> { ["status"] = "booked", ["payment_due"] = true }, statusCode: StatusCodes.Status201Created),
            RegisterOutcome.Waitlisted => Results.Json(new Dictionary<string, object> { ["status"] = "waitlisted" }, statusCode: StatusCodes.Status202Accepted),
            RegisterOutcome.NotFound => Refused("not_found", StatusCodes.Status404NotFound),
            RegisterOutcome.BookingNotOpen => Refused("booking_not_open", StatusCodes.Status409Conflict),
            _ => Refused("booking_failed", StatusCodes.Status400BadRequest),
        };
    }

    // #13825 — the facts of the caller's own booking of a class. A class they hold no booking for is 404, whether or not it exists.
    private static async Task<IResult> ReadBookedClassAsync(
        Guid slotId, HttpContext http, ResolveFirstPartyCallerHandler callers, IBookedClassClient booked, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        SpeakAsAsked(http);
        return await booked.GetAsync(caller.ActorId, slotId, http.RequestAborted) is { } mine
            ? Results.Json(mine, FirstPartyJson.Options)
            : Refused("not_found", StatusCodes.Status404NotFound);
    }

    // #13836 — the facts of a class the caller has not booked, and what they can do about it. A draft is 404, as a class that does not exist.
    private static async Task<IResult> ReadOpenClassAsync(
        Guid slotId, HttpContext http, ResolveFirstPartyCallerHandler callers, IOpenClassClient classes, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        SpeakAsAsked(http);
        return await classes.GetAsync(caller.ActorId, slotId, http.RequestAborted) is { } open
            ? Results.Json(open, FirstPartyJson.Options)
            : Refused("not_found", StatusCodes.Status404NotFound);
    }

    // #14073 — the queue of a full class. What may be joined is what the sheet offers (IOpenClassClient), and a second press is told the place is already theirs.
    private static async Task<IResult> JoinQueueAsync(
        Guid slotId, HttpContext http, ResolveFirstPartyCallerHandler callers, IOpenClassClient classes, IEventDetailClient events, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        if (await classes.GetAsync(caller.ActorId, slotId, http.RequestAborted) is not { } open)
            return Refused("not_found", StatusCodes.Status404NotFound);

        var outcome = open.Action switch
        {
            OpenClassAction.Waiting => RegisterOutcome.Waitlisted,
            OpenClassAction.Queue => await events.JoinWaitlistAsync(slotId, caller.ActorId, http.RequestAborted),
            _ => open.OpensAtUtc is null ? RegisterOutcome.Failed : RegisterOutcome.BookingNotOpen,
        };
        // Two presses at once: the other one has just joined.
        if (outcome == RegisterOutcome.Failed && await events.GetMyQueueEntryAsync(slotId, caller.ActorId, http.RequestAborted) is not null)
            outcome = RegisterOutcome.Waitlisted;

        return outcome switch
        {
            RegisterOutcome.Waitlisted => Results.Json(new Dictionary<string, object> { ["status"] = "waitlisted" }, statusCode: StatusCodes.Status202Accepted),
            RegisterOutcome.NotFound => Refused("not_found", StatusCodes.Status404NotFound),
            RegisterOutcome.BookingNotOpen => Refused("booking_not_open", StatusCodes.Status409Conflict),
            _ => Refused("queue_failed", StatusCodes.Status400BadRequest),
        };
    }

    // Both look the entry up among the caller's own, so another person's is 404.
    private static async Task<IResult> LeaveQueueAsync(
        Guid entryId, HttpContext http, ResolveFirstPartyCallerHandler callers, IEventDetailClient events, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        return await events.LeaveMyQueueAsync(entryId, caller.ActorId, http.RequestAborted) ? Results.NoContent() : Refused("not_found", StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> DeclineOfferAsync(
        Guid slotId, Guid entryId, HttpContext http, ResolveFirstPartyCallerHandler callers, IEventDetailClient events, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        return await events.DeclineMyOfferAsync(slotId, entryId, caller.ActorId, http.RequestAborted) ? Results.NoContent() : Refused("not_found", StatusCodes.Status404NotFound);
    }

    // #14075 / DEC-451 — who of the caller's shared membership can be booked on the class. The membership and its children are the caller's own: no one else's is read.
    private static async Task<IResult> ReadFamilyAsync(
        Guid slotId, HttpContext http, ResolveFirstPartyCallerHandler callers, IFamilyBookingClient families, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        return await families.GetAsync(slotId, caller.ActorId, http.RequestAborted) is { } family
            ? Results.Json(family, FirstPartyJson.Options)
            : Refused("not_found", StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> BookFamilyAsync(
        Guid slotId, HttpContext http, ResolveFirstPartyCallerHandler callers, IFamilyBookingClient families, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        var request = await BodyAsync<BookFamilyRequest>(http);
        if (request?.Children is not { Count: > 0 and <= MaxFamilyBooking } children)
            return Refused("invalid_request", StatusCodes.Status400BadRequest);

        // A person who is not of the caller's membership refuses the whole request: nobody is booked for them.
        if (await families.GetAsync(slotId, caller.ActorId, http.RequestAborted) is not { } family || children.Any(id => family.Children.All(c => c.ClientId != id)))
            return Refused("not_found", StatusCodes.Status404NotFound);

        var booked = await families.BookAsync(slotId, caller.ActorId, children, http.RequestAborted);
        return Results.Json(new Dictionary<string, object> { ["booked"] = booked });
    }

    private static async Task<IResult> CancelFamilyAsync(
        Guid slotId, Guid bookingId, HttpContext http, ResolveFirstPartyCallerHandler callers, IFamilyBookingClient families, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        if (await families.GetAsync(slotId, caller.ActorId, http.RequestAborted) is not { } family || family.Children.All(c => c.BookingId != bookingId))
            return Refused("not_found", StatusCodes.Status404NotFound);

        return Cancelled(await families.CancelAsync(slotId, caller.ActorId, bookingId, http.RequestAborted));
    }

    // #13836 — «Наступне заняття». Nothing to offer is an ordinary answer, not an error: 204.
    private static async Task<IResult> ReadNextClassAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, INextClassClient next, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        return await next.GetAsync(caller.ActorId, http.RequestAborted) is { } offer ? Results.Json(offer, FirstPartyJson.Options) : Results.NoContent();
    }

    // Idempotent: an offer already hidden, or one that is no longer made, answers the same.
    private static async Task<IResult> HideNextClassAsync(
        Guid afterSlotId, HttpContext http, ResolveFirstPartyCallerHandler callers, INextClassClient next, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        await next.HideAsync(caller.ActorId, afterSlotId, http.RequestAborted);
        return Results.NoContent();
    }

    // The booking must be one of the token's person's own: it is looked up in THEIR upcoming bookings, which also gives its slot, so no slot id is taken from the caller.
    private static async Task<IResult> CancelBookingAsync(
        Guid id, HttpContext http, ResolveFirstPartyCallerHandler callers, IStudentBookingClient bookings, IEventDetailClient events,
        PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        var own = (await bookings.GetUpcomingBookingsAsync(caller.ActorId, http.RequestAborted)).FirstOrDefault(b => b.BookingId == id);
        if (own is null)
            return Refused("not_found", StatusCodes.Status404NotFound);

        return Cancelled(await events.CancelAsync(own.SlotId, own.BookingId, "student_cancelled", http.RequestAborted));
    }

    private static IResult Cancelled(CancelOutcome outcome) => outcome switch
    {
        CancelOutcome.Cancelled => Results.Json(new Dictionary<string, object> { ["status"] = "cancelled", ["refund_kept"] = false }),
        CancelOutcome.CancelledWithoutRefund => Results.Json(new Dictionary<string, object> { ["status"] = "cancelled", ["refund_kept"] = true }),
        CancelOutcome.ClassStarted => Refused("class_started", StatusCodes.Status409Conflict),
        _ => Refused("cancel_failed", StatusCodes.Status400BadRequest),
    };

    // net11 3.7 (#11872): the shell's FCM or APNs token. The session is the CALLER'S own (the bearer token's), never a path or body value, so a device can only ever register
    // or remove its own token. What a request can carry is checked here; the aggregate guards only against a caller's own mistake.
    private static async Task<IResult> RegisterPushTokenAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, RegisterDevicePushTokenHandler register, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        PushTokenRequest? request;
        try
        {
            request = await http.Request.ReadFromJsonAsync<PushTokenRequest>(http.RequestAborted);
        }
        catch (System.Text.Json.JsonException)
        {
            request = null;
        }

        if (request is null || !TryReadProvider(request.Provider, out var provider)
            || string.IsNullOrWhiteSpace(request.Token) || request.Token.Length > DevicePushToken.TokenMaxLength)
            return Refused("invalid_request", StatusCodes.Status400BadRequest);

        await register.HandleAsync(new RegisterDevicePushTokenCommand(caller.ActorId, caller.SessionId, provider, request.Token), http.RequestAborted);
        return Results.NoContent();
    }

    // Idempotent, like the revoke of RFC 7009: a device with no token answers the same as one that had it.
    private static async Task<IResult> RemovePushTokenAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, RemoveDevicePushTokenHandler remove, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        await remove.HandleAsync(new RemoveDevicePushTokenCommand(caller.ActorId, caller.SessionId), http.RequestAborted);
        return Results.NoContent();
    }

    // «Події» (#13850): the caller's own events, in the language the request asks for.
    private static async Task<IResult> ListEventsAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IMyEventsClient events, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        SpeakAsAsked(http);
        return Results.Json(await events.GetAsync(caller.ActorId, http.RequestAborted), FirstPartyJson.Options);
    }

    // «Потребує дії» (#13856): what waits for the caller, in the language the request asks for.
    private static async Task<IResult> ListActionsAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IMyActionsClient actions, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        SpeakAsAsked(http);
        return Results.Json(await actions.GetAsync(caller.ActorId, http.RequestAborted), FirstPartyJson.Options);
    }

    // The calendar (#13874): the caller's own classes of the window, in the language the request asks for.
    private static async Task<IResult> ReadCalendarAsync(
        DateTimeOffset? from, DateTimeOffset? to, HttpContext http, ResolveFirstPartyCallerHandler callers, IMyCalendarClient calendar, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (!IsCalendarWindow(from, to))
            return Refused("invalid_request", StatusCodes.Status400BadRequest);

        SpeakAsAsked(http);
        return Results.Json(await calendar.GetAsync(caller.ActorId, from!.Value, to!.Value, http.RequestAborted), FirstPartyJson.Options);
    }

    private static async Task<IResult> ListFollowedClassesAsync(
        DateTimeOffset? from, DateTimeOffset? to, HttpContext http, ResolveFirstPartyCallerHandler callers, IMyCalendarClient calendar, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (!IsCalendarWindow(from, to))
            return Refused("invalid_request", StatusCodes.Status400BadRequest);

        SpeakAsAsked(http);
        return Results.Json(await calendar.GetFollowedAsync(caller.ActorId, from!.Value, to!.Value, http.RequestAborted), FirstPartyJson.Options);
    }

    // The largest window a calendar draws is six weeks of a month; a day more is room for a change of the clock.
    private static bool IsCalendarWindow(DateTimeOffset? from, DateTimeOffset? to) => from < to && to - from <= TimeSpan.FromDays(43);

    // «Як пройшло?» (#13864): the question about a finished class, asked of the caller alone. Nothing to answer (another person's class, a closed window, an answered question) is 404.
    private static async Task<IResult> ReadReflectionAsync(
        Guid occurrenceId, HttpContext http, ResolveFirstPartyCallerHandler callers, ITrustReflectionClient reflections, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        SpeakAsAsked(http);
        return await reflections.GetAsync(caller.ActorId.Value, occurrenceId, http.RequestAborted) is { } question
            ? Results.Json(question, FirstPartyJson.Options)
            : Refused("not_found", StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> ConfirmPresenceAsync(
        Guid occurrenceId, HttpContext http, ResolveFirstPartyCallerHandler callers, ITrustReflectionClient reflections, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        var outcome = await reflections.ConfirmPresenceAsync(occurrenceId, caller.ActorId.Value, http.RequestAborted);
        return Results.Json(new Dictionary<string, string> { ["outcome"] = outcome.ToString() });
    }

    // Whom the signal is about comes from the body; the aggregate takes it only for an edge that is pending for the caller. One already given says so in its own word: an answer lost on
    // the way back is sent again by the person, and that is not a failure.
    private static async Task<IResult> IssueTrustSignalAsync(
        Guid occurrenceId, HttpContext http, ResolveFirstPartyCallerHandler callers, ITrustReflectionClient reflections, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        TrustSignalRequest? request;
        try
        {
            request = await http.Request.ReadFromJsonAsync<TrustSignalRequest>(FirstPartyJson.Options, http.RequestAborted);
        }
        catch (System.Text.Json.JsonException)
        {
            request = null;
        }

        if (request is not { Subject: { } subject, EdgeKind: { } edge, Sentiment: { } sentiment } || !Enum.IsDefined(edge) || !Enum.IsDefined(sentiment))
            return Refused("invalid_request", StatusCodes.Status400BadRequest);

        return await AnswerAsync(() => reflections.IssueAsync(occurrenceId, caller.ActorId.Value, subject, edge, sentiment, http.RequestAborted));
    }

    private static async Task<IResult> FinishReflectionAsync(
        Guid occurrenceId, HttpContext http, ResolveFirstPartyCallerHandler callers, ITrustReflectionClient reflections, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : await AnswerAsync(() => reflections.FinishAsync(occurrenceId, caller.ActorId.Value, http.RequestAborted));
    }

    private static async Task<IResult> ReadClassCreditAsync(
        Guid occurrenceId, HttpContext http, ResolveFirstPartyCallerHandler callers, ITrustReflectionClient reflections, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : Results.Json(await reflections.GetCreditAsync(occurrenceId, caller.ActorId.Value, http.RequestAborted), FirstPartyJson.Options);
    }

    private static async Task<IResult> AnswerAsync(Func<Task> answer)
    {
        try
        {
            await answer();
            return Results.NoContent();
        }
        catch (InvalidOperationException e) when (DomainErrorLocalizer.IsDomainErrorCode(e.Message))
        {
            return Refused(e.Message == "act.trust_signal_already_issued" ? "already_answered" : "reflection_refused", StatusCodes.Status409Conflict);
        }
    }

    // The pages of the web ignore Accept-Language on purpose (#2909: a browser's header is not a choice). A shell names the language its person chose in it, so here it is the answer's.
    internal static void SpeakAsAsked(HttpContext http)
    {
        var asked = http.Request.GetTypedHeaders().AcceptLanguage
            .OrderByDescending(l => l.Quality ?? 1)
            .Select(l => l.Value.ToString().Split('-')[0].ToLowerInvariant())
            .FirstOrDefault(SupportedCultures.Codes.Contains);
        if (asked is not null)
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo(asked);
    }

    private static async Task<IResult> CountNewEventsAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IMyEventsClient events, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : Results.Json(new Dictionary<string, int> { ["count"] = await events.CountNewAsync(caller.ActorId, http.RequestAborted) });
    }

    private static async Task<IResult> ReadAllEventsAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IMyEventsClient events, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        await events.ReadAllAsync(caller.ActorId, http.RequestAborted);
        return Results.NoContent();
    }

    // An event of another person is left alone and answered as one's own: the answer says nothing about whether it exists.
    private static async Task<IResult> ReadEventAsync(
        Guid id, HttpContext http, ResolveFirstPartyCallerHandler callers, IMyEventsClient events, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        await events.ReadAsync(caller.ActorId, id, http.RequestAborted);
        return Results.NoContent();
    }

    private static async Task<IResult> HideEventAsync(
        Guid id, HttpContext http, ResolveFirstPartyCallerHandler callers, IMyEventsClient events, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        await events.HideAsync(caller.ActorId, id, http.RequestAborted);
        return Results.NoContent();
    }

    private static bool TryReadProvider(string? value, out DevicePushTokenProvider provider)
    {
        switch (value)
        {
            case "fcm":
                provider = DevicePushTokenProvider.Fcm;
                return true;
            case "apns":
                provider = DevicePushTokenProvider.Apns;
                return true;
            default:
                provider = default;
                return false;
        }
    }

    private sealed record PushTokenRequest(
        [property: System.Text.Json.Serialization.JsonPropertyName("provider")] string? Provider,
        [property: System.Text.Json.Serialization.JsonPropertyName("token")] string? Token);

    private sealed record TrustSignalRequest(Guid? Subject, ActRole? EdgeKind, TrustSentiment? Sentiment);

    // A membership holds a few people; a longer list is not a family.
    private const int MaxFamilyBooking = 20;

    private sealed record BookFamilyRequest([property: System.Text.Json.Serialization.JsonPropertyName("children")] IReadOnlyList<Guid>? Children);

    private sealed record BookRequest(
        [property: System.Text.Json.Serialization.JsonPropertyName("slot_id")] Guid SlotId,
        [property: System.Text.Json.Serialization.JsonPropertyName("attendance")] string? Attendance = null);

    // An unknown token is throttled by address before the database is read again, a known one by its person.
    internal static async Task<(FirstPartyCaller? Caller, IResult? Refusal)> AuthorizeAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var address = SecurityExtensions.ResolveClientIp(http);
        if (!ipLimits.TakeForAddress(address, 0))
            return (null, TooMany(http));

        http.Response.Headers.CacheControl = "no-store";
        var caller = AuthenticationHeaderValue.TryParse(http.Request.Headers.Authorization, out var header)
            && string.Equals(header.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase) && header.Parameter is { Length: > 0 } token
                ? await callers.HandleAsync(token, http.RequestAborted)
                : null;
        if (caller is null)
        {
            ipLimits.TakeForAddress(address, 1);
            http.Response.Headers.WWWAuthenticate = "Bearer error=\"invalid_token\"";
            return (null, Refused("invalid_token", StatusCodes.Status401Unauthorized));
        }

        return limits.TakeForPerson(caller.ActorId) ? (caller, null) : (null, TooMany(http));
    }

    private static IResult TooMany(HttpContext http)
    {
        http.Response.Headers.RetryAfter = RetryAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Refused("rate_limited", StatusCodes.Status429TooManyRequests);
    }

    internal static async Task<T?> BodyAsync<T>(HttpContext http) where T : class
    {
        try
        {
            return http.Request.HasJsonContentType() ? await http.Request.ReadFromJsonAsync<T>(FirstPartyJson.Options, http.RequestAborted) : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    internal static IResult Refused(string error, int status) =>
        Results.Json(new Dictionary<string, string> { ["error"] = error }, statusCode: status);
}
