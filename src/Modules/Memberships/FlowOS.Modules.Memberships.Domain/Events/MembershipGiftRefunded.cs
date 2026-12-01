// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Events;

/// <summary>An unactivated gift was returned to its buyer as an ordinary prepayment (D52-X39, пп. 5 п. 292.11).</summary>
public sealed record MembershipGiftRefunded(TenantId TenantId, MembershipGiftId GiftId, PlatformActorId Buyer, DateTimeOffset OccurredAt);
