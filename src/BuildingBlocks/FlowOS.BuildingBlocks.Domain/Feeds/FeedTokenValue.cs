// SPDX-License-Identifier: Apache-2.0
using System.Buffers.Text;

namespace FlowOS.BuildingBlocks.Domain.Feeds;

// The opaque, URL-safe token that stands in for an actor's identity in an unauthenticated public feed
// URL (docs/architecture/domain/integrations/ical-feed-blueprint.md — "Feed ownership"). Not a
// credential: raw byte generation is an infrastructure concern, but the SHAPE of a valid token — URL-safe
// base64, decoding to >=32 bytes of entropy — is a domain invariant (INV-INT-007) enforced here so no
// aggregate can be constructed with an opaque-in-name-only value.
public readonly record struct FeedTokenValue
{
    private const int MinimumEntropyBytes = 32;

    public string Value { get; }

    private FeedTokenValue(string value) => Value = value;

    public static FeedTokenValue From(string raw)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(raw);

        if (!Base64Url.IsValid(raw, out var decodedLength))
            throw new InvalidOperationException("feed_token.value_not_url_safe_base64");

        if (decodedLength < MinimumEntropyBytes)
            throw new InvalidOperationException("feed_token.value_too_short");

        return new FeedTokenValue(raw);
    }

    public override string ToString() => Value;
}
