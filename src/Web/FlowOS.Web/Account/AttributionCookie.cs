// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Attribution;
using Microsoft.AspNetCore.Http;

namespace FlowOS.Web.Account;

// SSR-side counterpart to wwwroot/js/attribution.js's localStorage-first-touch capture. The JS
// mirrors the same first-touch value into a cookie on every load, so a plain server-side form POST
// (no Blazor circuit, no IJSRuntime — e.g. /account/register) can read it straight off the request,
// the same reason ThemeCookie.cs reads flowos-theme instead of round-tripping through JS.
internal static class AttributionCookie
{
    public const string Name = "flowos-attribution";

    private static readonly JsonSerializerOptions SerializerOptions = new() { PropertyNameCaseInsensitive = true };

    public static AttributionInfo? Resolve(HttpContext? context) => Capture(Read(context));

    /// <summary>#12748 — the last non-direct touch, carried inside the same cookie.</summary>
    public static AttributionInfo? ResolveLast(HttpContext? context) => Capture(Read(context)?.Last);

    private static AttributionInfo? Capture(Payload? payload) =>
        payload is null
            ? null
            : AttributionInfo.Capture(
                payload.UtmSource,
                payload.UtmMedium,
                payload.UtmCampaign,
                payload.UtmTerm,
                payload.UtmContent,
                payload.ReferrerHost);

    private static Payload? Read(HttpContext? context)
    {
        var raw = context?.Request.Cookies[Name];
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        try
        {
            // The JS side writes the cookie via encodeURIComponent; ASP.NET Core's cookie parser
            // does not itself URL-decode values, so undo it here (a no-op if it ever did).
            return JsonSerializer.Deserialize<Payload>(Uri.UnescapeDataString(raw), SerializerOptions);
        }
        catch (JsonException)
        {
            // Malformed/tampered cookie — attribution is optional metadata, never worth failing
            // the conversion over.
            return null;
        }
    }

    private sealed record Payload(
        string? UtmSource,
        string? UtmMedium,
        string? UtmCampaign,
        string? UtmTerm,
        string? UtmContent,
        string? ReferrerHost,
        Payload? Last = null);
}
