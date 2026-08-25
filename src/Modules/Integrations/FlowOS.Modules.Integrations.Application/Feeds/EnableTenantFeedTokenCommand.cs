// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Integrations.Application.Feeds;

public sealed record EnableTenantFeedTokenCommand(TenantId TenantId, FeedKind Kind);

public sealed record TenantFeedTokenResult(bool Success, string? SubscribeToken, string? Error);
