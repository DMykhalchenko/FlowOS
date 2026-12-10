// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Modules.Platform.Application.Conversion;
using FlowOS.Modules.Platform.Domain.Conversion;
using FlowOS.Web.Account;
using FlowOS.Web.Analytics;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Web.Public;

// Public conversion form POST (#2635, DEC-312) — the SSR twin of AccountEndpoints' form handlers.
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
        // mandatory regardless of its C# default (#2168). A POST with no form at all is an empty application and
        // comes back as the board's error state, so a stale client of the removed e-mail form never gets a 500.
        var form = ctx.Request.HasFormContentType ? ctx.Request.Form : FormCollection.Empty;
        return await HandleRequestAsync(ctx, handler, form, ct);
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

        // #11962 — counted from the server for a visitor who consented; the page is then told so and draws no browser marker,
        // so the lead counts once. Otherwise the page's marker counts it, as before.
        var counted = ctx.RequestServices.GetService<IServerConversions>()?.TryCount(
            ctx, "generate_lead", new Dictionary<string, string> { ["source"] = "conversion_form" }) == true;
        // #7608 (D40-A4) — `bring_flowos_submit` with the role only, fired once by gtm-loader.js from the address and stripped from it.
        // The city is typed free text and may carry anything, so it does not leave the server (DEC-332, no personal data).
        var submitted = $"fos_evt={SubmitEvent}&fos_ep_role={role!.Value.ToString().ToLowerInvariant()}";
        return Results.Redirect(counted ? $"{Page}?done=1&{CountedQuery}&{submitted}" : $"{Page}?done=1&{submitted}");
    }

    internal const string SubmitEvent = "bring_flowos_submit";

    internal const string CountedQuery = "counted=1";

    private static string BuildRequestErrorRedirect(
        IReadOnlyCollection<string> invalid, ConversionLeadRole? role, string spaceName, string city)
    {
        var url = $"{Page}?error={Uri.EscapeDataString(string.Join(',', invalid))}";
        if (role is not null) url += $"&role={role.Value.ToString().ToLowerInvariant()}";
        if (spaceName.Length > 0) url += $"&space={Uri.EscapeDataString(spaceName)}";
        if (city.Length > 0) url += $"&city={Uri.EscapeDataString(city)}";
        return url;
    }
}
