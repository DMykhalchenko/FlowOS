// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Feeds;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Infrastructure;

public sealed class FeedTokenGeneratorTests
{
    [Fact]
    public void Generate_ProducesAValueThatSatisfiesTheDomainOpacityInvariant()
    {
        // FeedTokenValue.From would throw if the generator ever produced a non-url-safe or under-length
        // value — this is the contract test that ties infra generation to the domain's own invariant.
        var value = FeedTokenGenerator.Generate();

        Assert.False(string.IsNullOrWhiteSpace(value.Value));
    }

    [Fact]
    public void Generate_IsNotDeterministic_ConsecutiveCallsDiffer()
    {
        var a = FeedTokenGenerator.Generate();
        var b = FeedTokenGenerator.Generate();

        Assert.NotEqual(a, b);
    }
}
