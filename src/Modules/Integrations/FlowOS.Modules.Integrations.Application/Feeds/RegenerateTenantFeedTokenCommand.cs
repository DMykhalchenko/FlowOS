// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Integrations.Application.Feeds;

public sealed record RegenerateTenantFeedTokenCommand(TenantId TenantId, FeedKind Kind);
