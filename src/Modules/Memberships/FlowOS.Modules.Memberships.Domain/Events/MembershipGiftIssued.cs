// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Events;

/// <summary>A gift of a space's plan was paid for and issued (D52-X39). The code and the recipient's name are NOT in the event: an event is read by handlers and logs, and the code opens the gift.</summary>
public sealed record MembershipGiftIssued(
    TenantId TenantId,
    MembershipGiftId GiftId,
    Guid PlanId,
    PlatformActorId Buyer,
    DateTimeOffset ValidUntil,
    DateTimeOffset OccurredAt);
