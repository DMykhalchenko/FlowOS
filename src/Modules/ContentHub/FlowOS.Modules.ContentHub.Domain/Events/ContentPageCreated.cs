// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Domain.Events;

public sealed record ContentPageCreated(
    TenantId TenantId,
    ContentPageId PageId,
    Slug Slug,
    string Title,
    DateTimeOffset OccurredAt);
