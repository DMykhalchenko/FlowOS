// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Events;

// DEC-451 — a person left or was removed from a shared membership. Ids only, no personal data.
public sealed record MembershipMemberRemoved(
    TenantId TenantId,
    MembershipId MembershipId,
    MembershipClientId ClientId,
    DateTimeOffset OccurredAt);
