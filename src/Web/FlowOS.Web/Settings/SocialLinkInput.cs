// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;

namespace FlowOS.Web.Settings;

public enum SocialLinkInputKind
{
    Empty,
    Valid,
    Invalid,
}

// Url is the canonical absolute URL when Kind is Valid, and null otherwise.
public readonly record struct SocialLinkInputResult(SocialLinkInputKind Kind, string? Url);

// What the SocialLinks editor asks of a typed or pasted value BEFORE it raises a change. A thin adapter over
// SocialLink.TryCreate so the per-network rules (own-host collapse, foreign-host refusal, handle charset) live in
// the domain once; this type only names the three outcomes the editor reacts to differently.
public static class SocialLinkInput
{
    public static SocialLinkInputResult Validate(SocialNetwork network, string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return new SocialLinkInputResult(SocialLinkInputKind.Empty, null);

        return SocialLink.TryCreate(network, text, out var link)
            ? new SocialLinkInputResult(SocialLinkInputKind.Valid, link.Url)
            : new SocialLinkInputResult(SocialLinkInputKind.Invalid, null);
    }
}
