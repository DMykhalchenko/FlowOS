// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.BuildingBlocks.Application.Entitlements;

// The synchronous Pro-entitlement gate (#3179), callable from any module (Shop, Gamification) and the Web
// nav WITHOUT referencing Platform internals — it lives in BuildingBlocks, the one project every module
// already depends on. Implemented in Platform by reading the Subscription aggregate's GrantsPro (#3178):
// a DIRECT query, never an event — you do not gate a live request on an async reaction. A subject with no
// subscription is NOT Pro (that is the whole free/core product), which the implementation returns as false.
//
// It is the FIRST guard in each gated handler/surface (#3181/#3182) — before domain validation — and is
// tenant/actor-scoped with no global bypass.
public interface IProEntitlementQuery
{
    // Is this STUDIO (tenant) currently entitled to Pro?
    Task<bool> IsProAsync(TenantId tenant, CancellationToken cancellationToken);

    // Is this solo PRACTITIONER (platform actor) currently entitled to Pro?
    Task<bool> IsProAsync(PlatformActorId actor, CancellationToken cancellationToken);

    // Is this STUDIO (tenant) currently entitled to AT LEAST the given tier (#4476)? Distinct from
    // IsProAsync — DEC-088's tiers are cumulative, so IsProAsync stays the "any paid tier" check every
    // existing Shop/Gamification/payment-provider gate uses unchanged; this is for a future tier-specific
    // capability (e.g. a Business-only feature) that IsProAsync cannot express.
    Task<bool> IsAtLeastAsync(TenantId tenant, ProTier minimumTier, CancellationToken cancellationToken);

    // Is this solo PRACTITIONER (platform actor) currently entitled to AT LEAST the given tier (#4476)?
    Task<bool> IsAtLeastAsync(PlatformActorId actor, ProTier minimumTier, CancellationToken cancellationToken);
}
