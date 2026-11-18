// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Events;

public sealed record MembershipResumed(
    TenantId TenantId,
    MembershipId MembershipId,
    DateTimeOffset OccurredAt,
    // DEC-418 (#10847) — appended, never reordered (the outbox writes the payload): the pause days given back to the term.
    int PauseDaysGranted = 0);
