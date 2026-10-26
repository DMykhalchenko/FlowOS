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
        CancellationToken ct)
    {
        // Read from the form, never as a record parameter: the [FromForm] binder makes every record parameter
        // mandatory regardless of its C# default (#2168), and the board's form (#7575) posts other fields.
        var form = ctx.Request.HasFormContentType ? ctx.Request.Form : null;

        // #7575 — the board's form posts a `Role`; the earlier one never did. Both stay served until the page itself
        // moves to the board (layer 2/3), so the live form keeps working in between.
        if (form is not null && form.ContainsKey("Role"))
            return await HandleRequestAsync(ctx, handler, form, ct);

        var name = form?["Name"].ToString().Trim() ?? string.Empty;
        var email = form?["Email"].ToString().Trim() ?? string.Empty;
        var city = form?["City"].ToString().Trim() ?? string.Empty;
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

    // #7575 — an application from the board's form (DEC-312): the role, the space's name, one contact (a phone or a
    // Telegram handle), the city. The consent is the act of pressing «Надіслати» (owner 2026-10-26); the contact
    // is kept for an open lead only (DEC-323). A bad field comes back as `error=` with the values preserved,
    // except the contact, which is never put back into a URL: a phone in a query string lands in logs and history.
    private static async Task<IResult> HandleRequestAsync(
        HttpContext ctx, CaptureConversionLeadHandler handler, IFormCollection form, CancellationToken ct)
    {
        var spaceName = form["SpaceName"].ToString().Trim();
        var contact = form["Contact"].ToString().Trim();
        var city = form["City"].ToString().Trim();
        var role = Enum.TryParse<ConversionLeadRole>(form["Role"].ToString(), ignoreCase: true, out var parsedRole)
                   && Enum.IsDefined(parsedRole)
            ? parsedRole
            : (ConversionLeadRole?)null;

        var invalid = new List<string>();
        if (role is null) invalid.Add("role");
        if (spaceName.Length is 0 or > ConversionLead.MaxSpaceNameLength) invalid.Add("space");
        if (!LeadContact.TryParse(contact, out _)) invalid.Add("contact");
        if (city.Length is 0 or > ConversionLead.MaxCityLength) invalid.Add("city");

        if (invalid.Count > 0)
            return Results.Redirect(BuildRequestErrorRedirect(invalid, role, spaceName, city));

        try
        {
            await handler.HandleAsync(
                new CaptureConversionRequestCommand(role!.Value, spaceName, contact, city, AttributionCookie.Resolve(ctx)), ct);
        }
        catch (InvalidOperationException)
        {
            return Results.Redirect(BuildRequestErrorRedirect(["contact"], role, spaceName, city));
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // A concurrent double-submit lost the race to the (contact, lower(city)) unique index: the lead exists.
            return Results.Redirect($"{Page}?done=1");
        }

        return Results.Redirect($"{Page}?done=1");
    }

    private static string BuildRequestErrorRedirect(
        IReadOnlyCollection<string> invalid, ConversionLeadRole? role, string spaceName, string city)
    {
        var url = $"{Page}?error={Uri.EscapeDataString(string.Join(',', invalid))}";
        if (role is not null) url += $"&role={role.Value.ToString().ToLowerInvariant()}";
        if (spaceName.Length > 0) url += $"&space={Uri.EscapeDataString(spaceName)}";
        if (city.Length > 0) url += $"&city={Uri.EscapeDataString(city)}";
        return url;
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

