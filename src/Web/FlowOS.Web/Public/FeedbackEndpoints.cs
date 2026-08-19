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
public static class FeedbackEndpoints
{
    private const string Page = "/feedback";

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
        CancellationToken ct)
    {
        var name = request.Name?.Trim() ?? string.Empty;
        var email = request.Email?.Trim() ?? string.Empty;
        var message = request.Message?.Trim() ?? string.Empty;

        // Validate presence/length up front so an over-length or missing value is a graceful field error,
        // not an uncaught DbUpdateException → 500. Name and email are optional; message is required. The
        // aggregate re-checks the same limits as the authoritative backstop.
        var invalid = new List<string>();
        if (name.Length > FeedbackSubmission.MaxNameLength) invalid.Add("name");
        if (email.Length > 0
            && (!Email.TryCreate(email, out var parsedEmail) || parsedEmail.Value.Length > FeedbackSubmission.MaxEmailLength))
        {
            invalid.Add("email");
        }
        if (message.Length is 0 or > FeedbackSubmission.MaxMessageLength) invalid.Add("message");

        if (invalid.Count > 0)
            return Results.Redirect(BuildErrorRedirect(invalid, name, email, message));

        try
        {
            await handler.HandleAsync(
                new SubmitFeedbackCommand(name, email, message, AttributionCookie.Resolve(ctx)), ct);
        }
        catch (InvalidOperationException)
        {
            // The aggregate is the single validation authority; if it rejects something the light checks
            // above let through, fall back to the same retry state rather than a 500.
            return Results.Redirect(BuildErrorRedirect(["message"], name, email, message));
        }

        return Results.Redirect($"{Page}?done=1");
    }

    private static string BuildErrorRedirect(IReadOnlyCollection<string> invalid, string name, string email, string message)
    {
        var url = $"{Page}?error={Uri.EscapeDataString(string.Join(',', invalid))}";
        if (name.Length > 0) url += $"&name={Uri.EscapeDataString(name)}";
        if (email.Length > 0) url += $"&email={Uri.EscapeDataString(email)}";
        if (message.Length > 0) url += $"&message={Uri.EscapeDataString(message)}";
        return url;
    }
}

internal sealed record FeedbackSubmissionRequest(string? Name, string? Email, string? Message);
