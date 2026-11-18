// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Events;

// DEC-419 (#10848) — the term of a first-visit membership became final: at its first consumed visit, with the window moved to
// start on that day.
public sealed record MembershipTermFixed(
    TenantId TenantId,
    MembershipId MembershipId,
    DateTimeOffset ValidFrom,
    DateTimeOffset ValidUntil,
    DateTimeOffset OccurredAt);
