using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Events;

public sealed record MembershipPurchaseCompleted(
    TenantId TenantId,
    MembershipPurchaseId PurchaseId,
    MembershipClientId ClientId,
    MembershipId MembershipId,
    DateTimeOffset OccurredAt);
