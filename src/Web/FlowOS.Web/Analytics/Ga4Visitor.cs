// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;

namespace FlowOS.Web.Analytics;

/// <summary>
/// #11962 — who the browser is to GA4, read from its own cookies, and only for a visitor who granted analytics consent. The consent
/// is the `flowos-consent` cookie that consent.js writes; the client id is the `_ga` cookie the Google tag sets after that consent;
/// the session id is the property's `_ga_&lt;stream&gt;` cookie, so the conversion joins the session that brought the visitor (and its
/// ad click) instead of opening a new one. No consent, or no `_ga` (the tag never ran): null, and nothing about the visitor leaves the server.
/// </summary>
internal sealed record Ga4Visitor(string ClientId, string? SessionId, bool AdConsent)
{
    internal const string ConsentCookie = "flowos-consent";

    internal static Ga4Visitor? Read(IRequestCookieCollection cookies, string measurementId)
    {
        if (!TryReadConsent(cookies[ConsentCookie], out var analytics, out var marketing) || !analytics)
            return null;

        var clientId = ClientIdOf(cookies["_ga"]);
        if (clientId is null)
            return null;

        var stream = measurementId.StartsWith("G-", StringComparison.Ordinal) ? measurementId[2..] : measurementId;
        return new Ga4Visitor(clientId, SessionIdOf(cookies["_ga_" + stream]), marketing);
    }

    // `GA1.1.1234567890.1700000000` → `1234567890.1700000000`, the id GA4 itself uses as client_id.
    internal static string? ClientIdOf(string? cookie)
    {
        if (string.IsNullOrWhiteSpace(cookie))
            return null;
        var parts = cookie.Split('.');
        if (parts.Length < 4 || !parts[^2].All(char.IsAsciiDigit) || !parts[^1].All(char.IsAsciiDigit))
            return null;
        return $"{parts[^2]}.{parts[^1]}";
    }

    // Two formats are in the wild: `GS1.1.1700000000.3.1.…` (the session id is the third field) and `GS2.1.s1700000000$o3$g1$t…`.
    internal static string? SessionIdOf(string? cookie)
    {
        if (string.IsNullOrWhiteSpace(cookie))
            return null;
        var parts = cookie.Split('.');
        if (parts.Length < 3)
            return null;
        var field = parts[2];
        if (field.StartsWith('s'))
            field = field[1..].Split('$')[0];
        return field.Length > 0 && field.All(char.IsAsciiDigit) ? field : null;
    }

    internal static bool TryReadConsent(string? cookie, out bool analytics, out bool marketing)
    {
        analytics = false;
        marketing = false;
        if (string.IsNullOrWhiteSpace(cookie))
            return false;
        try
        {
            var json = cookie.TrimStart().StartsWith('{') ? cookie : Uri.UnescapeDataString(cookie);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            analytics = root.TryGetProperty("analytics", out var a) && a.ValueKind == JsonValueKind.True;
            marketing = root.TryGetProperty("marketing", out var m) && m.ValueKind == JsonValueKind.True;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
