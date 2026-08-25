// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Feeds;

namespace FlowOS.BuildingBlocks.Application.Feeds;

// Port over the raw byte generation FlowOS.BuildingBlocks.Infrastructure.Feeds.FeedTokenGenerator does
// (blueprint calls that an infrastructure concern) — an Application-layer command handler cannot
// reference Infrastructure directly (Domain → Application → Infrastructure → UI, AGENTS.md), so this
// is what a handler depends on instead.
public interface IFeedTokenGenerator
{
    FeedTokenValue Generate();
}
