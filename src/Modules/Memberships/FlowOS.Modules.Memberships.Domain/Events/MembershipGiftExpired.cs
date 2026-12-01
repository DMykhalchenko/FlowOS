// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Events;

/// <summary>An unactivated gift passed its date and is now the stored state Expired; no membership was created (D52-X39).</summary>
public sealed record MembershipGiftExpired(TenantId TenantId, MembershipGiftId GiftId, DateTimeOffset OccurredAt);
