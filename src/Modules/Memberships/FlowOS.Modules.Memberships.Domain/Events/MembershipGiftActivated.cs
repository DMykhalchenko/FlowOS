// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Events;

/// <summary>The recipient activated a gift: an ordinary membership in their name exists (D52-X39).</summary>
public sealed record MembershipGiftActivated(
    TenantId TenantId,
    MembershipGiftId GiftId,
    PlatformActorId Recipient,
    MembershipId MembershipId,
    DateTimeOffset OccurredAt);
