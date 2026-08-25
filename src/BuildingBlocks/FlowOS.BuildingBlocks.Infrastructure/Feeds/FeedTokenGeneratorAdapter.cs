// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Feeds;
using FlowOS.BuildingBlocks.Domain.Feeds;

namespace FlowOS.BuildingBlocks.Infrastructure.Feeds;

public sealed class FeedTokenGeneratorAdapter : IFeedTokenGenerator
{
    public FeedTokenValue Generate() => FeedTokenGenerator.Generate();
}
