// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.SEO.IndexNow;

/// <summary>
/// IndexNow configuration (#5628). Bound from <c>Seo:IndexNow</c>.
/// </summary>
/// <remarks>
/// <para>
/// IndexNow pushes a changed URL to Bing (and Yandex) instead of waiting to be crawled. It matters here
/// because the pages that change most on FlowOS — a studio's or a practitioner's own published pages —
/// are exactly the ones a crawler revisits least often.
/// </para>
/// <para>
/// <b>The key is PUBLIC by design, not a secret.</b> The protocol works by having the site host the key
/// at <c>https://host/&lt;key&gt;.txt</c>, which is what proves the submitter controls the domain, so it
/// is ordinary configuration rather than a secret store entry. What it must not be is <i>shared</i>
/// between stands: a key configured on staging would let staging announce staging URLs under its own
/// host, which is harmless but pointless, and a key COPIED from prod to staging would let staging
/// announce URLs for the production host, which is not.
/// </para>
/// <para>
/// <b>Absent means off, and off is a normal state.</b> With no key, nothing is registered: no key
/// endpoint, no submissions, and one informational log line at startup rather than one warning per
/// event. That is what makes this safe to merge before the key exists — and the reason it is stated
/// here is that "the feature did nothing" and "the feature is broken" otherwise look identical in a
/// log.
/// </para>
/// </remarks>
internal sealed class IndexNowOptions
{
    internal const string SectionName = "Seo:IndexNow";

    /// <summary>
    /// The IndexNow key: 8–128 characters, hexadecimal, as the protocol requires. Empty disables the
    /// whole feature.
    /// </summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>
    /// Where submissions go. Overridable so a test can point it at a local stub, and because the
    /// protocol lets any participating engine's endpoint accept for all of them.
    /// </summary>
    public string Endpoint { get; set; } = "https://api.indexnow.org/indexnow";

    /// <summary>
    /// Whether the key is present AND well-formed. A malformed key is treated as absent rather than
    /// submitted: the API answers 422 for one, and a 422 per publish is a broken feature that looks
    /// like a working one in every place except the endpoint's own response.
    /// </summary>
    internal bool IsConfigured => IsWellFormedKey(Key);

    internal static bool IsWellFormedKey(string key) =>
        key.Length is >= 8 and <= 128 && key.All(Uri.IsHexDigit);
}
