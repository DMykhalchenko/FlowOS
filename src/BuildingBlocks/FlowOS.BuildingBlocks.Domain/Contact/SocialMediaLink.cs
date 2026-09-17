// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Contact;

/// <summary>
/// An optional, unverified informational URL a person supplies about themselves (FlowOS#4789).
/// Deliberately minimal — well-formed-or-absent is the only invariant. Unlike <see cref="Email"/> or
/// <see cref="PhoneNumber"/>, this is not a contact channel: it carries no verification semantics and
/// gates nothing.
/// </summary>
public readonly record struct SocialMediaLink
{
    private const int MaxLength = 2048;

    public string Value { get; }

    private SocialMediaLink(string value) => Value = value;

    public static bool TryCreate(string? value, out SocialMediaLink link)
    {
        link = default;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var trimmed = value.Trim();
        if (trimmed.Length > MaxLength)
            return false;

        var candidate = trimmed;
        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            // A bare domain typed with no scheme — e.g. "instagram.com/username" — is how most people
            // name their own account (#5827). Retry once as https:// before rejecting outright; a value
            // that already names a scheme (even the wrong one, like ftp://) is left alone rather than
            // silently rewritten.
            if (trimmed.Contains("://", StringComparison.Ordinal) || trimmed.StartsWith("//", StringComparison.Ordinal))
                return false;

            candidate = "https://" + trimmed;
            if (!Uri.TryCreate(candidate, UriKind.Absolute, out uri) || uri.Scheme is not "https" || !uri.Host.Contains('.'))
                return false;
        }

        link = new SocialMediaLink(candidate);
        return true;
    }

    public static SocialMediaLink Create(string? value)
    {
        if (!TryCreate(value, out var link))
            throw new InvalidOperationException("contact.social_media_link_invalid");

        return link;
    }

    public override string ToString() => Value ?? string.Empty;
}
