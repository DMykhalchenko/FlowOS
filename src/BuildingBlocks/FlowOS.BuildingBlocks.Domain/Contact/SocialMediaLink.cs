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

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https"))
        {
            return false;
        }

        link = new SocialMediaLink(trimmed);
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
