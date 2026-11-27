// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Feedback;
using FlowOS.Modules.Platform.Domain.Feedback;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Web.Account;
using FlowOS.Web.Components;
using FlowOS.Web.Conversations;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Public;

// Public feedback form POST (#4153) — same SSR/PRG shape as ConversionEndpoints. A plain browser form
// POSTs here; we validate, capture the submission (attaching first-touch attribution read server-side
// from the flowos-attribution cookie), and PRG-redirect back to the page with ?done=1 or
// ?error=<fields> + the entered values preserved so the visitor can retry without re-typing.
//
// #5404 — a SECOND caller exists now: the authenticated /me/feedback page (docs/ui/pages/me/feedback)
// posts here too, and must PRG-redirect back to ITSELF, not to the public marketing page. The caller
// names its own return page via a `ReturnTo` hidden field, checked against a fixed allowlist —
// never trusted as-is, since this endpoint is AllowAnonymous with no antiforgery token and an
// unchecked redirect target would be an open redirect.
public static class FeedbackEndpoints
{
    private const string PublicPage = "/feedback";
    private const string AuthenticatedPage = "/me/feedback";

    private static string ResolveReturnPage(string? returnTo) =>
        returnTo == AuthenticatedPage ? AuthenticatedPage : PublicPage;

    public static WebApplication MapFeedbackEndpoints(this WebApplication app)
    {
        app.MapPost("/public/feedback", HandleFeedback)
           .AllowAnonymous()
           .DisableAntiforgery()
           // #4153 — a tight per-IP throttle (the "feedback" policy), same shape as "conversion": a genuine
           // single submission is never blocked, but a flood is 429'd before the handler runs, so nothing
           // is persisted. Toggle via RateLimiting:Feedback:Enabled.
           .RequireRateLimiting("feedback");

        return app;
    }

    private static async Task<IResult> HandleFeedback(
        HttpContext ctx,
        SubmitFeedbackHandler handler,
        AttachFeedbackSupportThreadHandler attachThread,
        IPlatformTelegramBindingRepository telegramBindings,
        [Microsoft.AspNetCore.Mvc.FromForm] FeedbackSubmissionRequest request,
        // A separate scalar parameter, NOT a member of FeedbackSubmissionRequest: minimal API's
        // [FromForm] complex-type binder requires every constructor parameter's key to be present in
        // the posted form (even empty) or the whole bind 400s — measured directly, this endpoint's
        // ORIGINAL 3-field callers (which never send ReturnTo) all 400'd the moment it joined that
        // record. A standalone [FromForm] scalar has no such requirement and is simply null when absent.
        [Microsoft.AspNetCore.Mvc.FromForm] string? returnTo,
        // #6977 — the "notify me" opt-in, a standalone [FromForm] scalar for the same binder reason as
        // returnTo above: an HTML checkbox posts a value only when ticked, so this is null when the box is
        // unchecked and when the public (anonymous) form, which does not render it, posts at all.
        [Microsoft.AspNetCore.Mvc.FromForm] string? notifyMe,
        // DEC-328 — the type, the screen the form was opened from and the reply channel. Standalone optional scalars for the same
        // binder reason as returnTo: the pages that do not ask for them yet post none of them, and a missing key must not 400 the form.
        [Microsoft.AspNetCore.Mvc.FromForm] string? kind,
        [Microsoft.AspNetCore.Mvc.FromForm] string? screen,
        [Microsoft.AspNetCore.Mvc.FromForm] string? replyChannel,
        // DEC-322 / DEC-328 K-F2 — the space the form was opened about (a parameter of the page that linked here) and the sender's tick that lets
        // an operator pass the text on to it. The tick is only meaningful with a space, exactly as the form only offers it with one.
        [Microsoft.AspNetCore.Mvc.FromForm] string? space,
        [Microsoft.AspNetCore.Mvc.FromForm] string? handOver,
        [Microsoft.AspNetCore.Mvc.FromForm] string? spaceName,
        // D52-X28 (DEC-425): a signed-in person's report becomes the first message of their conversation «Підтримка FlowOS».
        IConversationsClient conversations,
        IStringLocalizer<SharedResource> localizer,
        ILogger<FeedbackSubmissionRequest> logger,
        CancellationToken ct)
    {
        var returnPage = ResolveReturnPage(returnTo);
        var name = request.Name?.Trim() ?? string.Empty;
        var email = request.Email?.Trim() ?? string.Empty;
        var message = request.Message?.Trim() ?? string.Empty;

        // #5604 — a SIGNED-IN caller's name/email are hidden fields the page itself resolved from the
        // account (MeFeedbackPage.OnInitializedAsync), never typed, so they get no length/format
        // pre-check here: a value the server put there is trusted the way any other server-resolved
        // value is, and the aggregate's own invariants remain the backstop if it somehow isn't. An
        // ANONYMOUS caller has no account to answer for them and no other way to be reached, so this is
        // exactly where "email is optional" stops being true (#5604's DoD) — the report is otherwise
        // unanswerable, matching the task objective.
        var isAuthenticated = ctx.User.Identity?.IsAuthenticated == true;

        var invalid = new List<string>();
        if (!isAuthenticated)
        {
            if (name.Length > FeedbackSubmission.MaxNameLength) invalid.Add("name");
            if (email.Length == 0
                || !Email.TryCreate(email, out var parsedEmail)
                || parsedEmail.Value.Length > FeedbackSubmission.MaxEmailLength)
            {
                invalid.Add("email");
            }
        }
        if (message.Length is 0 or > FeedbackSubmission.MaxMessageLength) invalid.Add("message");

        // DEC-328 — an absent value is Unspecified (the pages that do not ask yet); a value that is not one of the sender's own
        // choices is a refusal, never a silent fallback. Duplicate is the operator's. «Не треба» is for a signed-in person only
        // (K-F1: an anonymous report with no way back is unanswerable, #5604). Telegram is for a signed-in person whose account has an
        // active platform Telegram binding — checked below, so it is never a promise nobody can keep.
        var parsedKind = ParseKind(kind);
        if (parsedKind is null) invalid.Add("kind");
        // D52-X28: the form of a signed-in person no longer asks where to answer — the answer comes into their conversation. An explicit choice a caller still posts is checked as before.
        var parsedChannel = string.IsNullOrWhiteSpace(replyChannel) && isAuthenticated && returnPage == AuthenticatedPage
            ? FeedbackReplyChannel.Conversation
            : ParseReplyChannel(replyChannel, isAuthenticated);
        if (parsedChannel is null) invalid.Add("replyChannel");

        // The reach-back id: kept for «notify me» (#6977) and for a Telegram reply, which can only find the person through it.
        var wantsTelegram = parsedChannel is FeedbackReplyChannel.Telegram;
        Guid? signedInActor = Guid.TryParse(ctx.User.FindFirst(FlowClaimTypes.PlatformActorId)?.Value, out var signedIn) ? signedIn : null;
        if (wantsTelegram
            && (signedInActor is null
                || !await telegramBindings.HasActiveBindingAsync(new PlatformActorId(signedInActor.Value), ct)))
        {
            invalid.Add("replyChannel");
        }
        if (screen?.Length > FeedbackSubmission.MaxScreenLength) invalid.Add("screen");

        Guid? contextSpace = null;
        if (!string.IsNullOrWhiteSpace(space))
        {
            if (Guid.TryParse(space, out var parsedSpace) && parsedSpace != Guid.Empty)
                contextSpace = parsedSpace;
            else
                invalid.Add("space");
        }

        var allowHandOver = !string.IsNullOrEmpty(handOver);
        if (allowHandOver && contextSpace is null) invalid.Add("handOver");

        // #6977 — the opt-in survived the form post; carry it through a validation-error round-trip too. A
        // native checkbox posts nothing when unticked, so without this the error redirect would drop it and
        // the person would re-submit with the opt-in silently lost after fixing their message.
        var optedIn = !string.IsNullOrEmpty(notifyMe);

        if (invalid.Count > 0)
            return Results.Redirect(BuildErrorRedirect(returnPage, invalid, name, email, message, optedIn, kind, screen, replyChannel, space, handOver, spaceName));

        // #6977 — only a signed-in caller who ticked "notify me" gets a reach-back id; an anonymous visitor
        // has no actor to resolve (their channel would be email, a separate open question), so SubmittedBy
        // stays null and the submission is captured actor-less exactly as before.
        PlatformActorId? submittedBy = null;
        if (isAuthenticated && (optedIn || wantsTelegram) && signedInActor is { } actorId)
            submittedBy = new PlatformActorId(actorId);

        var traceId = System.Diagnostics.Activity.Current?.TraceId.ToString();
        int number;
        try
        {
            number = await handler.HandleAsync(
                new SubmitFeedbackCommand(
                    name, email, message, AttributionCookie.Resolve(ctx), submittedBy,
                    parsedKind!.Value, screen, AppVersion, traceId, parsedChannel!.Value,
                    contextSpace, allowHandOver),
                ct);
        }
        catch (InvalidOperationException)
        {
            // The aggregate is the single validation authority; if it rejects something the light checks
            // above let through, fall back to the same retry state rather than a 500.
            return Results.Redirect(BuildErrorRedirect(returnPage, ["message"], name, email, message, optedIn, kind, screen, replyChannel, space, handOver, spaceName));
        }

        // The text they sent is the first message of the thread, so «there you can also clarify» is true from the start. A failure here never loses the report: the submission is
        // already captured and the thread is the copy (the person sees the sent screen either way, and the operator has the report).
        if (parsedChannel is FeedbackReplyChannel.Conversation && signedInActor is { } threadActor)
        {
            try
            {
                var sentToThread = await conversations
                    .SendToSupportAsync(threadActor, null, ThreadText(localizer, parsedKind!.Value, message, screen), ct);
                if (sentToThread.Kind != ConversationsResultKind.Success)
                    logger.LogWarning("Feedback F-{Number} was captured but its text did not reach the support thread: {Kind} {Message}", number, sentToThread.Kind, sentToThread.Message);
                else
                    // The operator's thread reads the report's type, screen and TraceId, and passes it to a space, by this link (#11550, D52-X41).
                    await attachThread.HandleAsync(new AttachFeedbackSupportThreadCommand(number, sentToThread.Value), ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Feedback F-{Number} was captured but writing it into the support thread failed", number);
            }
        }

        // The sent screen tells the sender the number to quote, the error number added for them and the channel the answer will come by (board FeedbackSent).
        var sent = $"{returnPage}?done=1&n={number}&ch={parsedChannel.Value}";
        if (!string.IsNullOrEmpty(traceId)) sent += $"&trace={Uri.EscapeDataString(traceId)}";
        if (allowHandOver)
        {
            sent += "&handed=1";
            if (!string.IsNullOrWhiteSpace(spaceName)) sent += $"&spaceName={Uri.EscapeDataString(spaceName.Trim()[..Math.Min(spaceName.Trim().Length, MaxSpaceNameLength)])}";
        }
        return Results.Redirect(sent);
    }

    // Board ChatSupport: «Помилка · Оплатила заняття о 13:58, … Екран: Оплата заняття» — the type, the person's words, the screen they were on. A thread message holds at most 2000
    // characters (MessageText); a longer report is cut with an ellipsis here — the submission itself keeps every word.
    private const int ThreadTextMax = 1900;

    internal static string ThreadText(IStringLocalizer<SharedResource> localizer, FeedbackKind kind, string message, string? screen)
    {
        var kindWord = kind switch
        {
            FeedbackKind.Complaint => localizer["MeFeedback.KindComplaint"].Value,
            FeedbackKind.Idea => localizer["MeFeedback.KindIdea"].Value,
            _ => localizer["MeFeedback.KindBug"].Value,
        };
        var text = $"{kindWord} · {message}";
        if (!string.IsNullOrWhiteSpace(screen))
            text += $" {string.Format(System.Globalization.CultureInfo.CurrentCulture, localizer["MeFeedback.ThreadScreen"].Value, screen.Trim())}";

        return text.Length <= ThreadTextMax ? text : text[..(ThreadTextMax - 1)].TrimEnd() + "…";
    }

    // The name is only the label of the sent screen (the endpoint hands over by id), so it is cut rather than refused.
    private const int MaxSpaceNameLength = 120;

    // The build the sender was on, read on the server: a value the browser posts about itself is not evidence of the version.
    private static readonly string AppVersion = typeof(FeedbackEndpoints).Assembly
        .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
        .OfType<System.Reflection.AssemblyInformationalVersionAttribute>()
        .FirstOrDefault()?.InformationalVersion ?? "0.0.0";

    private static FeedbackKind? ParseKind(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return FeedbackKind.Unspecified;
        return Enum.TryParse<FeedbackKind>(raw, ignoreCase: true, out var kind)
            && kind is FeedbackKind.Bug or FeedbackKind.Complaint or FeedbackKind.Idea
            ? kind
            : null;
    }

    private static FeedbackReplyChannel? ParseReplyChannel(string? raw, bool isAuthenticated)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return FeedbackReplyChannel.Unspecified;
        if (!Enum.TryParse<FeedbackReplyChannel>(raw, ignoreCase: true, out var channel))
            return null;
        return channel switch
        {
            FeedbackReplyChannel.Email => channel,
            FeedbackReplyChannel.Telegram when isAuthenticated => channel,
            FeedbackReplyChannel.None when isAuthenticated => channel,
            _ => null,
        };
    }

    private static string BuildErrorRedirect(
        string returnPage, IReadOnlyCollection<string> invalid, string name, string email, string message, bool notifyMe,
        string? kind = null, string? screen = null, string? replyChannel = null, string? space = null, string? handOver = null, string? spaceName = null)
    {
        var url = $"{returnPage}?error={Uri.EscapeDataString(string.Join(',', invalid))}";
        if (name.Length > 0) url += $"&name={Uri.EscapeDataString(name)}";
        if (email.Length > 0) url += $"&email={Uri.EscapeDataString(email)}";
        if (message.Length > 0) url += $"&message={Uri.EscapeDataString(message)}";
        if (notifyMe) url += "&notifyMe=true";

        // The choices of the form survive a refused send, as the text does.
        foreach (var (key, value) in new[] { ("kind", kind), ("screen", screen), ("replyChannel", replyChannel), ("space", space), ("spaceName", spaceName), ("handOver", handOver) })
        {
            if (!string.IsNullOrEmpty(value))
                url += $"&{key}={Uri.EscapeDataString(value)}";
        }

        return url;
    }
}

internal sealed record FeedbackSubmissionRequest(string? Name, string? Email, string? Message);
