// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Integrations.Application.Feeds;

public sealed record GetTenantFeedTokenForActorQuery(TenantId TenantId, FeedKind Kind);

public sealed record TenantFeedTokenStatusDto(bool IsActive, string? SubscribeToken, DateTimeOffset? IssuedAt, DateTimeOffset? RotatedAt);
