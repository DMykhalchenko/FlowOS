// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Events;

// #7486 / DEC-277 item 5 — this module's step of the host's merge of two clients: a membership of the retired client now belongs to
// the survivor. Ids only, no personal data.
public sealed record MembershipMovedOnClientMerge(
    TenantId TenantId,
    MembershipId MembershipId,
    MembershipClientId SurvivorClientId,
    MembershipClientId RetiredClientId,
    DateTimeOffset OccurredAt);
