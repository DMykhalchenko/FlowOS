// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Events;

public sealed record MembershipActivated(
    TenantId TenantId,
    MembershipId MembershipId,
    MembershipClientId ClientId,
    string PlanName,
    int InitialVisits,
    DateTimeOffset ValidFrom,
    DateTimeOffset ValidUntil,
    DateTimeOffset OccurredAt);
