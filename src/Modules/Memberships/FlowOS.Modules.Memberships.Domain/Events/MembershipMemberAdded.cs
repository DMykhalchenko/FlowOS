// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Events;

// DEC-451 — a person was added to a shared membership. Ids only, no personal data.
public sealed record MembershipMemberAdded(
    TenantId TenantId,
    MembershipId MembershipId,
    MembershipClientId ClientId,
    DateTimeOffset OccurredAt);
