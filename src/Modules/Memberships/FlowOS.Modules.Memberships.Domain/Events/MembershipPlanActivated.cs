using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Events;

public sealed record MembershipPlanActivated(
    TenantId TenantId,
    MembershipPlanId PlanId,
    DateTimeOffset OccurredAt);
