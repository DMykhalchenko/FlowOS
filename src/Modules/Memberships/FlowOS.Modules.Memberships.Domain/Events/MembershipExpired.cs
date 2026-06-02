using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Events;

public sealed record MembershipExpired(
    TenantId TenantId,
    MembershipId MembershipId,
    DateTimeOffset OccurredAt);
