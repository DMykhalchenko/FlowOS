// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Domain.Events;

public sealed record ContentPageUnpublished(
    TenantId TenantId,
    ContentPageId PageId,
    DateTimeOffset OccurredAt);
