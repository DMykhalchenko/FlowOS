// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Modules.Platform.Application.Conversion;
using FlowOS.Modules.Platform.Domain.Conversion;
using FlowOS.Web.Account;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Web.Public;

// Public locale-density conversion form POST (#2635) — the SSR twin of AccountEndpoints' form handlers.
// A plain browser form POSTs here; we validate, capture the lead (attaching first-touch attribution read
// server-side from the flowos-attribution cookie), and PRG-redirect back to the page with ?done=1 or
// ?error=<fields> + the entered values preserved so the visitor can retry without re-typing.
public static class ConversionEndpoints
{
    private const string Page = "/bring-flowos";

    public static WebApplication MapConversionEndpoints(this WebApplication app)
    {
        app.MapPost("/public/conversion", HandleConversion)
           .AllowAnonymous()
           .DisableAntiforgery()
           // #2886 — a tight per-IP throttle (the "conversion" policy): a genuine single submission is never
           // blocked, but a bot flooding unique (email, city) leads is 429'd before the handler runs, so no
           // lead is persisted. Toggle via RateLimiting:Conversion:Enabled.
           .RequireRateLimiting("conversion");

        return app;
    }

    private static async Task<IResult> HandleConversion(
        HttpContext ctx,
        CaptureConversionLeadHandler handler,
        [Microsoft.AspNetCore.Mvc.FromForm] ConversionLeadRequest request,
        CancellationToken ct)
    {
        var name = request.Name?.Trim() ?? string.Empty;
        var email = request.Email?.Trim() ?? string.Empty;
        var city = request.City?.Trim() ?? string.Empty;
        // Discipline is optional — read straight from the form, never as a record parameter with a default:
        // the [FromForm] binder makes any record parameter mandatory regardless of its C# default (#2168).
        var discipline = ctx.Request.HasFormContentType ? ctx.Request.Form["Discipline"].ToString().Trim() : string.Empty;

        // Validate presence AND length up front so an over-length value (a long paste, or a crafted POST past
        // the <select>) is a graceful field error, not an uncaught DbUpdateException (22001) → 500. The
        // aggregate re-checks the same limits as the authoritative backstop.
        var invalid = new List<string>();
        if (name.Length is 0 or > ConversionLead.MaxNameLength) invalid.Add("name");
        if (!Email.TryCreate(email, out var parsedEmail) || parsedEmail.Value.Length > ConversionLead.MaxEmailLength) invalid.Add("email");
        if (city.Length is 0 or > ConversionLead.MaxCityLength) invalid.Add("city");
        if (discipline.Length > ConversionLead.MaxDisciplineLength) invalid.Add("discipline");

        if (invalid.Count > 0)
            return Results.Redirect(BuildErrorRedirect(invalid, name, email, city, discipline));

        try
        {
            await handler.HandleAsync(
                new CaptureConversionLeadCommand(name, email, city, discipline, AttributionCookie.Resolve(ctx)), ct);
        }
        catch (InvalidOperationException)
        {
            // The aggregate is the single validation authority; if it rejects something the light checks
            // above let through, fall back to the same retry state rather than a 500.
            return Results.Redirect(BuildErrorRedirect(["email"], name, email, city, discipline));
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // A concurrent double-submit lost the race to the (email, lower(city)) unique index after both
            // passed the handler's dedupe check. The lead now exists, so this is the idempotent-success case,
            // not an error — show the same confirmation the winning request gets.
            return Results.Redirect($"{Page}?done=1");
        }

        return Results.Redirect($"{Page}?done=1");
    }

    private static string BuildErrorRedirect(
        IReadOnlyCollection<string> invalid, string name, string email, string city, string discipline)
    {
        var url = $"{Page}?error={Uri.EscapeDataString(string.Join(',', invalid))}";
        if (name.Length > 0) url += $"&name={Uri.EscapeDataString(name)}";
        if (email.Length > 0) url += $"&email={Uri.EscapeDataString(email)}";
        if (city.Length > 0) url += $"&city={Uri.EscapeDataString(city)}";
        if (discipline.Length > 0) url += $"&discipline={Uri.EscapeDataString(discipline)}";
        return url;
    }
}

internal sealed record ConversionLeadRequest(string? Name, string? Email, string? City);
