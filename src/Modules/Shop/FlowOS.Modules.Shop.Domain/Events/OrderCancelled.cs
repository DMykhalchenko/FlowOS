// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Domain.ValueObjects;

namespace FlowOS.Modules.Shop.Domain.Events;

public sealed record OrderCancelled(TenantId TenantId, OrderId OrderId, DateTimeOffset OccurredAt);
