// SPDX-License-Identifier: Apache-2.0
using System.Diagnostics.CodeAnalysis;

namespace FlowOS.Web.Account;

/// <summary>
/// #5448 — reads a <c>?returnUrl=</c> back as the public booking route it may be, so the sign-in door can
/// say what the visitor is signing in to DO.
///
/// <para>Two rules, and both are the point of having this in one place rather than inline in the page:</para>
/// <list type="bullet">
/// <item><description><b>Local rooted paths only</b>, the same shape
/// <see cref="FlowOS.Web.Localization.CultureEndpoints"/> already applies to the redirect itself: one
/// leading <c>/</c>, never <c>//</c> or <c>/\</c> (protocol-relative and backslash forms a browser reads as
/// another origin), and no control characters. A <c>returnUrl</c> is attacker-composable — it is whatever
/// was in the link the visitor clicked.</description></item>
/// <item><description><b>Nothing parsed here is ever rendered.</b> This returns a slug and a slot id used to
/// LOOK THE CLASS UP; every word on screen comes back from that read. The door has been an echo of its own
/// query twice already — <c>?error=</c> (#5201) put attacker-chosen prose in the product's voice, and
/// <c>?phone=</c> (#5236) asserted a code was sent to a string nobody sent anything to.</description></item>
/// </list>
/// </summary>
public static class BookingReturnUrl
{
    private const string StudioPrefix = "/s/";
    private const string BookSegment = "/book/";
    private const string BuySegment = "/buy/";
    private const string GiftQuery = "?gift=1";

    /// <summary>
    /// True when <paramref name="returnUrl"/> is exactly <c>/s/{slug}/book/{slotId}</c> — no query, no
    /// fragment, no extra segments. Anything else (absent, another route, a crafted value) is false, and
    /// the caller renders the door exactly as it does without a return URL.
    /// </summary>
    public static bool TryParseBooking(
        string? returnUrl,
        [NotNullWhen(true)] out string? tenantSlug,
        out Guid slotId)
        => TryParse(returnUrl, BookSegment, out tenantSlug, out slotId);

    /// <summary>
    /// #13725 (D52-K30) — true when <paramref name="returnUrl"/> is exactly <c>/s/{slug}/buy/{planId}</c>, or the same with
    /// <c>?gift=1</c>: the two addresses the purchase page sends a guest away with. Any other query is false.
    /// </summary>
    public static bool TryParsePlan(
        string? returnUrl,
        [NotNullWhen(true)] out string? tenantSlug,
        out Guid planId,
        out bool asGift)
    {
        asGift = returnUrl is not null && returnUrl.EndsWith(GiftQuery, StringComparison.Ordinal);
        return TryParse(asGift ? returnUrl![..^GiftQuery.Length] : returnUrl, BuySegment, out tenantSlug, out planId);
    }

    private static bool TryParse(string? returnUrl, string segment, [NotNullWhen(true)] out string? tenantSlug, out Guid id)
    {
        tenantSlug = null;
        id = Guid.Empty;

        if (!IsLocalPath(returnUrl))
            return false;

        // A query or fragment would make this a different address than the one the shape below describes,
        // and appending either is the cheapest way to try to smuggle something past a prefix check.
        if (returnUrl!.AsSpan().IndexOfAny('?', '#') >= 0)
            return false;

        if (!returnUrl.StartsWith(StudioPrefix, StringComparison.Ordinal))
            return false;

        var rest = returnUrl.AsSpan(StudioPrefix.Length);
        var at = rest.IndexOf(segment, StringComparison.Ordinal);
        if (at <= 0)
            return false;

        var slug = rest[..at];
        var last = rest[(at + segment.Length)..];

        // Exactly two segments after /s/: a slug that is one segment, and an id that is one segment.
        if (slug.Contains('/') || last.Contains('/'))
            return false;

        if (!Guid.TryParseExact(last, "D", out var parsed))
            return false;

        tenantSlug = slug.ToString();
        id = parsed;
        return true;
    }

    // Matches ASP.NET's IsLocalUrl for the rooted-path case, the same test CultureEndpoints.ResolveReturnUrl
    // applies before redirecting to it.
    private static bool IsLocalPath([NotNullWhen(true)] string? url) =>
        !string.IsNullOrEmpty(url)
        && url[0] == '/'
        && (url.Length == 1 || (url[1] != '/' && url[1] != '\\'))
        && !url.Any(char.IsControl);
}
