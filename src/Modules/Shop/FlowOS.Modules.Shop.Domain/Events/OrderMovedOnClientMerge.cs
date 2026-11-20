// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Domain.ValueObjects;

namespace FlowOS.Modules.Shop.Domain.Events;

// #7486 / DEC-277 item 5 — this module's step of the host's merge of two clients: a shop order of the retired client now belongs to the survivor.
// Ids only, no personal data.
public sealed record OrderMovedOnClientMerge(
    TenantId TenantId,
    OrderId OrderId,
    ShopClientId PreviousClientId,
    ShopClientId NewClientId,
    DateTimeOffset OccurredAt);
