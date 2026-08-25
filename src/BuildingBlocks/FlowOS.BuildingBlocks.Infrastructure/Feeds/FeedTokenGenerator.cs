// SPDX-License-Identifier: Apache-2.0
using System.Buffers.Text;
using System.Security.Cryptography;
using FlowOS.BuildingBlocks.Domain.Feeds;

namespace FlowOS.BuildingBlocks.Infrastructure.Feeds;

// Raw byte generation is the one piece of the feed-token lifecycle the ical-feed-blueprint.md calls an
// infrastructure concern; FeedTokenValue.From enforces the domain-level opacity/length invariant on
// whatever this produces. Shared by every module that issues a feed token (Practitioner, Integrations)
// rather than duplicated per module, since it is a single security-sensitive primitive, not business logic.
public static class FeedTokenGenerator
{
    private const int EntropyBytes = 32;

    public static FeedTokenValue Generate()
    {
        Span<byte> bytes = stackalloc byte[EntropyBytes];
        RandomNumberGenerator.Fill(bytes);
        var encoded = Base64Url.EncodeToString(bytes);
        return FeedTokenValue.From(encoded);
    }
}
