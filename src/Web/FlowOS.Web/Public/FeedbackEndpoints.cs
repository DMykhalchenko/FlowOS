// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Modules.Platform.Application.Feedback;
using FlowOS.Modules.Platform.Domain.Feedback;
using FlowOS.Web.Account;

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
        [Microsoft.AspNetCore.Mvc.FromForm] FeedbackSubmissionRequest request,
        // A separate scalar parameter, NOT a member of FeedbackSubmissionRequest: minimal API's
        // [FromForm] complex-type binder requires every constructor parameter's key to be present in
        // the posted form (even empty) or the whole bind 400s — measured directly, this endpoint's
        // ORIGINAL 3-field callers (which never send ReturnTo) all 400'd the moment it joined that
        // record. A standalone [FromForm] scalar has no such requirement and is simply null when absent.
        [Microsoft.AspNetCore.Mvc.FromForm] string? returnTo,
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

        if (invalid.Count > 0)
            return Results.Redirect(BuildErrorRedirect(returnPage, invalid, name, email, message));

        try
        {
            await handler.HandleAsync(
                new SubmitFeedbackCommand(name, email, message, AttributionCookie.Resolve(ctx)), ct);
        }
        catch (InvalidOperationException)
        {
            // The aggregate is the single validation authority; if it rejects something the light checks
            // above let through, fall back to the same retry state rather than a 500.
            return Results.Redirect(BuildErrorRedirect(returnPage, ["message"], name, email, message));
        }

        return Results.Redirect($"{returnPage}?done=1");
    }

    private static string BuildErrorRedirect(
        string returnPage, IReadOnlyCollection<string> invalid, string name, string email, string message)
    {
        var url = $"{returnPage}?error={Uri.EscapeDataString(string.Join(',', invalid))}";
        if (name.Length > 0) url += $"&name={Uri.EscapeDataString(name)}";
        if (email.Length > 0) url += $"&email={Uri.EscapeDataString(email)}";
        if (message.Length > 0) url += $"&message={Uri.EscapeDataString(message)}";
        return url;
    }
}

internal sealed record FeedbackSubmissionRequest(string? Name, string? Email, string? Message);
