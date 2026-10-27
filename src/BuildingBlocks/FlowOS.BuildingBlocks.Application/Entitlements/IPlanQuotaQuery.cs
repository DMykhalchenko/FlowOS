// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.BuildingBlocks.Application.Entitlements;

// The LIMIT a plan puts on a countable thing (DEC-221 item 3), callable from any module without referencing
// Platform: the same place and the same shape as IProEntitlementQuery, and plan-agnostic in the same way
// (DEC-093 — one paid subscription, so the answer is "limited" or "not limited", never a ladder).
//
// It returns the limit and nothing else. There is no counter store and no "remaining": the consumer owns the
// thing being counted (Leasing its rentable halls, Scheduling its online classes) and compares its own count
// with the limit — Platform cannot count what it does not own, and a count kept here would drift from the
// rows it describes. `null` means no limit (a subject that is entitled to Pro); a number is the most the
// subject may have, and 0 is a legitimate limit (the thing is not available to them at all).
public interface IPlanQuotaQuery
{
    // The limit for this STUDIO (tenant), or null when it has none.
    Task<int?> LimitAsync(TenantId tenant, QuotaKind kind, CancellationToken cancellationToken);

    // The limit for this solo PRACTITIONER (platform actor), or null when they have none.
    Task<int?> LimitAsync(PlatformActorId actor, QuotaKind kind, CancellationToken cancellationToken);

    // The limit a studio that does not exist yet starts with: a new studio is on the free plan, whoever creates it (#8649).
    int? NewStudioLimit(QuotaKind kind);
}
