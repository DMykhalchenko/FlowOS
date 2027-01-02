// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.BuildingBlocks.Domain.Attribution;

/// <summary>
/// Reads a booking's first-touch <see cref="AttributionInfo"/> as an <see cref="AttributionChannel"/>
/// (#9981, visibility baseline §2.3 and §9). A tag the owner wrote (utm_*) speaks for itself and is
/// read first; only a link with NO tag is judged by the site that sent it — that is the case the
/// issue names: «first-touch referring host is a search engine (and no utm) → organic».
/// The host lists are the whole definition, so they are small and each is pinned by a test.
/// </summary>
public static class AttributionChannelClassifier
{
    // Only the host is ever stored (AttributionInfo drops the path and query), so a search engine is told by
    // its host alone. Google serves every country domain (google.com.ua, google.de …); the rest are listed.
    private static readonly Regex GoogleSearchHost = new(@"^(www\.)?google\.[a-z]{2,3}(\.[a-z]{2})?$", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly string[] SearchEngineDomains =
    [
        "bing.com", "duckduckgo.com", "yahoo.com", "yandex.com", "yandex.ru", "yandex.ua", "ecosia.org", "search.brave.com",
        "baidu.com", "search.ukr.net", "meta.ua", "startpage.com", "qwant.com",
    ];

    // The Android Google app and Chrome's search box send an app host instead of a site.
    private static readonly string[] SearchEngineAppHosts = ["com.google.android.googlequicksearchbox"];

    private static readonly string[] MapsHosts = ["maps.google.com", "maps.apple.com", "maps.app.goo.gl", "goo.gl", "waze.com"];

    private static readonly string[] SocialDomains =
    [
        "instagram.com", "facebook.com", "fb.com", "t.co", "twitter.com", "x.com", "t.me", "telegram.org", "tiktok.com",
        "linkedin.com", "youtube.com", "whatsapp.com", "threads.com", "threads.net", "pinterest.com",
    ];

    private static readonly string[] SocialSources =
    [
        "instagram", "facebook", "telegram", "tiktok", "whatsapp", "linkedin", "youtube", "twitter", "x", "threads", "pinterest",
    ];

    public static AttributionChannel Classify(AttributionInfo? attribution)
    {
        if (attribution is not { IsEmpty: false } a)
            return AttributionChannel.Direct;

        var source = Lower(a.UtmSource);
        var medium = Lower(a.UtmMedium);
        var tagged = source is not null || medium is not null || a.UtmCampaign is not null || a.UtmTerm is not null || a.UtmContent is not null;

        // DEC-341 (#7635): an address the owner copied out of FlowOS is not a campaign of its own. With nothing else tagged it is judged
        // as it was before it carried the mark — by the site that sent the visitor (a post on Instagram is Social, no referrer is Direct).
        if (source == "link" && medium == "flowos" && a.UtmCampaign is null && a.UtmTerm is null && a.UtmContent is null)
            return ClassifyHost(Lower(a.ReferrerHost));

        if (tagged)
            return ClassifyTag(source, medium);

        return ClassifyHost(Lower(a.ReferrerHost));
    }

    private static AttributionChannel ClassifyTag(string? source, string? medium)
    {
        if (source == "widget" || medium == "widget")
            return AttributionChannel.Widget;
        if (source == "qr" || medium == "qr")
            return AttributionChannel.Qr;
        if (medium == "organic")
            return AttributionChannel.Organic;
        if (medium == "maps" || source is "maps" or "google-maps" or "gbp" or "google-business")
            return AttributionChannel.Maps;
        // #14115: the link FlowOS puts on the sticker of a story. Only with our own medium: a `story` an owner tags by hand is a campaign of theirs.
        if (source == "story" && medium == "flowos")
            return AttributionChannel.Social;
        if (medium is "social" or "social-media" || (source is not null && SocialSources.Contains(source)))
            return AttributionChannel.Social;

        return AttributionChannel.Campaign;
    }

    private static AttributionChannel ClassifyHost(string? host)
    {
        if (host is null)
            return AttributionChannel.Direct;
        if (IsSearchEngine(host))
            return AttributionChannel.Organic;
        if (MapsHosts.Contains(host))
            return AttributionChannel.Maps;
        if (SocialDomains.Any(d => IsHostOrSubdomain(host, d)))
            return AttributionChannel.Social;

        return AttributionChannel.Referral;
    }

    private static bool IsSearchEngine(string host) =>
        GoogleSearchHost.IsMatch(host)
        || SearchEngineAppHosts.Contains(host)
        || SearchEngineDomains.Any(d => IsHostOrSubdomain(host, d));

    private static bool IsHostOrSubdomain(string host, string domain) =>
        host == domain || host.EndsWith("." + domain, StringComparison.Ordinal);

    private static string? Lower(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToLowerInvariant();
}
