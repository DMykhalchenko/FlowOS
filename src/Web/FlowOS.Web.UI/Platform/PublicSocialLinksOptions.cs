// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Platform;

/// <summary>
/// FlowOS's own social accounts, linked from the public footer (#5617). Bound from <c>Public:Social</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Configuration, not markup — this is #5194's rule, not a preference.</b> That issue removed the
/// literal string "LiqPay" from the footer because a hardcoded provider name becomes a false claim the
/// moment the provider changes, and it changed within the month. A social account is the same shape: it
/// can be renamed, moved or closed, and a dead link in the footer is the kind of thing nobody notices
/// because nobody clicks their own footer.
/// </para>
/// <para>
/// <b>An unset link renders nothing.</b> Not a placeholder, not a "soon" tag — #5096 removed the last
/// two of those from this footer, and #4911 before it had already demoted them from links to spans,
/// because inside a labelled cluster of destinations a non-destination is worse than a 404: the label
/// promises its members are places you can go. So the cluster simply carries fewer links until an
/// account exists.
/// </para>
/// <para>
/// <b>Word marks, not logos, and that is a legal position rather than a style choice (#5617).</b>
/// Displaying a third party's LOGO generally needs written permission — Cloudflare's trademark policy
/// says so outright, with one narrow exception for its own unaltered web badges, and Hetzner publishes
/// no permissive policy at all, so the default applies. Using the brand's NAME in word form to identify
/// it is ordinary nominative use and needs nobody's approval. The footer therefore names each network
/// in text. The one mark that is an image is the acquirer's, and that one is displayed because the
/// acquirer REQUIRES it (#5021) — an obligation, not a decoration.
/// </para>
/// </remarks>
internal sealed class PublicSocialLinksOptions
{
    internal const string SectionName = "Public:Social";

    public string LinkedIn { get; set; } = string.Empty;

    public string Facebook { get; set; } = string.Empty;

    public string Instagram { get; set; } = string.Empty;

    public string Threads { get; set; } = string.Empty;

    public string YouTube { get; set; } = string.Empty;

    /// <summary>
    /// The configured accounts, in display order, as (label, absolute url) pairs. Empty when none is
    /// configured, which is the state that makes the cluster render no social links at all. The order is
    /// the boards' (#11943: <c>LandingPhoneFooterContacts</c>, <c>DeskLandingFooter</c>).
    /// </summary>
    internal IReadOnlyList<(string Label, string Url)> Configured =>
        new[]
        {
            ("LinkedIn", LinkedIn),
            ("Facebook", Facebook),
            ("Instagram", Instagram),
            ("Threads", Threads),
            ("YouTube", YouTube),
        }
            .Where(link => IsUsable(link.Item2))
            .ToArray();

    /// <summary>
    /// An absolute http(s) URL. A relative or malformed value is dropped rather than rendered: it would
    /// otherwise resolve against our own host and produce a footer link to a FlowOS page that does not
    /// exist, which is harder to spot than an obviously missing link.
    /// </summary>
    private static bool IsUsable(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var parsed)
        && (parsed.Scheme == Uri.UriSchemeHttps || parsed.Scheme == Uri.UriSchemeHttp);
}
