using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Modules.Platform.Application.Conversion;
using FlowOS.Web.Account;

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
           .DisableAntiforgery();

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

        var invalid = new List<string>();
        if (name.Length == 0) invalid.Add("name");
        if (!Email.TryCreate(email, out _)) invalid.Add("email");
        if (city.Length == 0) invalid.Add("city");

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
