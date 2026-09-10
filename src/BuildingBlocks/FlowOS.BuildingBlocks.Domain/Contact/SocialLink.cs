// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Contact;

/// <summary>
/// One of an actor's own accounts elsewhere, published on their public page: a <see cref="SocialNetwork"/>
/// plus the absolute URL it resolves to. Used by both <c>PractitionerProfile</c> (#5514) and <c>Tenant</c>
/// (#5499) — a studio's front door and a practitioner's speak the same language for this region.
/// </summary>
/// <remarks>
/// <b>Not the same type as <see cref="SocialMediaLink"/>.</b> <see cref="SocialMediaLink"/> is a single,
/// unverified URL a STUDENT supplies about themselves (#4789) — one link, no network attached, no
/// resolution. <see cref="SocialLink"/> is a NETWORK plus the URL it resolves to, and it USES
/// <see cref="SocialMediaLink"/> internally to hold that resolved URL once the handle/URL input has been
/// normalized. The two sit in the same namespace because the second is built from the first, not because
/// they mean the same thing.
///
/// The actor types EITHER a handle (<c>@maria</c>) or a URL, and this type resolves both to the same
/// stored absolute URL — so the public page renders a link without parsing anything, and two actors who
/// typed the same account in different forms are stored identically. Self-declared and unverified, exactly
/// like <see cref="SocialMediaLink"/>: nothing here checks that the account belongs to whoever typed it,
/// and nothing gates on it.
///
/// Moved here from <c>FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerSocialLink</c> (#5499) so
/// Platform's <c>Tenant</c> can carry the same shape without Platform referencing Practitioner (or vice
/// versa) — see <see cref="SocialNetwork"/>'s own remark.
/// </remarks>
public readonly record struct SocialLink
{
    // Deliberately permissive, and not per-network: another platform's handle rules are that platform's
    // to change, and a domain that mirrored them would reject valid accounts the week they change. The
    // only thing that must hold on this side is that the value is a single, well-formed URL path segment.
    private const int MaxHandleLength = 64;

    public SocialNetwork Network { get; }
    public SocialMediaLink Link { get; }

    public string Url => Link.Value;

    private SocialLink(SocialNetwork network, SocialMediaLink link)
    {
        Network = network;
        Link = link;
    }

    public static SocialLink Create(SocialNetwork network, string? input)
    {
        if (!TryCreate(network, input, out var link))
            throw new InvalidOperationException("contact.social_link_invalid");

        return link;
    }

    public static bool TryCreate(SocialNetwork network, string? input, out SocialLink link)
    {
        link = default;

        if (string.IsNullOrWhiteSpace(input))
            return false;

        var trimmed = input.Trim();
        var resolved = Resolve(network, trimmed);

        if (resolved is null || !SocialMediaLink.TryCreate(resolved, out var url))
            return false;

        link = new SocialLink(network, url);
        return true;
    }

    private static string? Resolve(SocialNetwork network, string input)
    {
        var profileUrl = ProfileUrlFormat(network);

        if (Uri.TryCreate(input, UriKind.Absolute, out var uri))
        {
            if (uri.Scheme is not ("http" or "https"))
                return null;

            // A URL on the network's OWN host collapses to the canonical handle form, so
            // `www.instagram.com/maria/` and `@maria` do not become two different stored values.
            if (profileUrl is not null && IsHostOf(network, uri))
            {
                var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);

                // More than one segment means the URL addresses something this normalization does not
                // model — `youtube.com/channel/UC…`, a locale prefix, a post. Keep it as given rather
                // than rewriting it into a link to somewhere else.
                if (segments.Length != 1)
                    return input;

                var handle = segments[0].TrimStart('@');
                return IsHandle(handle) ? string.Format(profileUrl, handle) : input;
            }

            // A network WITH a handle namespace refuses a URL pointing anywhere else: the row is labelled
            // «Instagram» on a public page, and a row that says Instagram and opens something else is a
            // mislabelled link, not a lenient one. Networks without a namespace (Viber, Сайт) have no
            // "elsewhere" to be wrong about, so any absolute URL is theirs to give.
            return profileUrl is null ? input : null;
        }

        // Not a URL, so it can only be a handle — and only for a network that has a handle namespace.
        if (profileUrl is null)
            return null;

        var bare = input.TrimStart('@');
        return IsHandle(bare) ? string.Format(profileUrl, bare) : null;
    }

    /// <summary>
    /// The canonical profile-URL shape for a network with a handle namespace, or <c>null</c> for one
    /// without: Viber addresses a phone through opaque invite links, and Сайт is by definition not a
    /// namespace at all. Those two accept an absolute URL and nothing else.
    /// </summary>
    private static string? ProfileUrlFormat(SocialNetwork network) => network switch
    {
        SocialNetwork.Instagram => "https://instagram.com/{0}",
        SocialNetwork.Telegram => "https://t.me/{0}",
        SocialNetwork.Facebook => "https://facebook.com/{0}",
        SocialNetwork.TikTok => "https://tiktok.com/@{0}",
        SocialNetwork.YouTube => "https://youtube.com/@{0}",
        _ => null
    };

    private static bool IsHostOf(SocialNetwork network, Uri uri)
    {
        var host = uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
            ? uri.Host[4..]
            : uri.Host;

        return network switch
        {
            SocialNetwork.Instagram => Is(host, "instagram.com"),
            SocialNetwork.Telegram => Is(host, "t.me") || Is(host, "telegram.me"),
            SocialNetwork.Facebook => Is(host, "facebook.com") || Is(host, "fb.com") || Is(host, "m.facebook.com"),
            SocialNetwork.TikTok => Is(host, "tiktok.com"),
            SocialNetwork.YouTube => Is(host, "youtube.com"),
            _ => false
        };

        static bool Is(string host, string expected) => string.Equals(host, expected, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsHandle(string value)
    {
        if (value.Length is 0 or > MaxHandleLength)
            return false;

        foreach (var c in value)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('.' or '_' or '-'))
                return false;
        }

        return true;
    }

    public override string ToString() => Url;
}
