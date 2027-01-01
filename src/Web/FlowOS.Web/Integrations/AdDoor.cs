// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.Modules.Integrations.Application.AdsConversions;
using FlowOS.Modules.Integrations.Domain.AdsConversions;
using FlowOS.Web.Analytics;

namespace FlowOS.Web.Integrations;

/// <summary>
/// The visitor of an ad at an HTTP door (#13976). The page's memory ends with the POST, so the form carries the owner and the click in one hidden field;
/// the country, the refusal in the cookie notice and the switch are read again from the request.
/// </summary>
internal static class AdDoor
{
    private const string VisitorCookie = "flowos_ad_visitor";
    private const string OffCookiePrefix = "flowos_ad_off_";

    public static string FieldOf(AdPrivacyOwner owner) => $"{owner.RecipientKey}|{owner.ClickId}";

    public static AdVisitor? VisitorOf(HttpContext context, string? field)
    {
        if (field?.Split('|') is not [var recipientKey, var clickId] || AdsRecipientKey.Parse(recipientKey) is null || !MetaClickMark.IsClickId(clickId))
            return null;

        var request = context.Request;
        if (!AdCountry.IsCounted(AdCountry.Read(request)) || RefusesMarketing(request.Cookies[Ga4Visitor.ConsentCookie])
            || request.Cookies.ContainsKey(OffCookiePrefix + recipientKey.Replace(':', '_')))
            return null;

        var key = KeyOf(request) ?? Guid.NewGuid();
        // Read by the browser module ad-privacy and by the block on the privacy policy, so it is not HttpOnly; it opens nothing but the deletion of this browser's own events.
        context.Response.Cookies.Append(VisitorCookie, key.ToString(), new CookieOptions
        {
            MaxAge = AdClickPermission.Lifetime,
            Path = "/",
            SameSite = SameSiteMode.Lax,
            Secure = request.IsHttps,
            HttpOnly = false,
        });
        return new AdVisitor(recipientKey, key, clickId, request.Headers.UserAgent.ToString());
    }

    public static Guid? KeyOf(HttpRequest request) => ParseKey(request.Cookies[VisitorCookie]);

    public static void Forget(HttpResponse response) => response.Cookies.Delete(VisitorCookie);

    public static Guid? ParseKey(string? key) => Guid.TryParse(key, out var visitor) && visitor != Guid.Empty ? visitor : null;

    // No choice made is not a refusal.
    internal static bool RefusesMarketing(string? cookie)
    {
        if (string.IsNullOrWhiteSpace(cookie))
            return false;
        try
        {
            using var choice = JsonDocument.Parse(cookie.TrimStart().StartsWith('{') ? cookie : Uri.UnescapeDataString(cookie));
            var root = choice.RootElement;
            return root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("decided", out var decided) && decided.ValueKind == JsonValueKind.True
                && !(root.TryGetProperty("marketing", out var marketing) && marketing.ValueKind == JsonValueKind.True);
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
