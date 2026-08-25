using System.Buffers.Text;
using System.Security.Cryptography;
using FlowOS.BuildingBlocks.Application.Feeds;
using FlowOS.BuildingBlocks.Domain.Feeds;

namespace FlowOS.Tests.Unit.Practitioner.Application;

// Real random bytes (not the production FeedTokenGenerator — that lives in Infrastructure, which
// Application tests must not reference) so every call satisfies FeedTokenValue.From's own
// opacity/length invariant and, incidentally, is distinct per call — which lets a rotation test
// assert the token actually changed.
internal sealed class FakeFeedTokenGenerator : IFeedTokenGenerator
{
    public FeedTokenValue Generate()
    {
        Span<byte> bytes = stackalloc byte[32];
        RandomNumberGenerator.Fill(bytes);
        return FeedTokenValue.From(Base64Url.EncodeToString(bytes));
    }
}
