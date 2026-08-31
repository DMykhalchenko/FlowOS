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

    // DEAD MECHANISM, kept deliberately and named as such (#4476). Built for DEC-088's three cumulative
    // tiers; DEC-093 (owner correction 2026-08-26) established that FlowOS sells ONE paid subscription,
    // so there is no ladder to be "at least" on. Measured 2026-09-01 across src/: NO consumer calls it
    // — every reference is this declaration, ProEntitlementQuery's implementation of it, or a comment
    // — against 35 references to IsProAsync. IsProAsync is THE entitlement check: every Shop /
    // Gamification / payment-provider gate uses it, and it is plan-agnostic (Subscription.GrantsPro
    // reads Status, never Plan).
    // Retained rather than deleted so a future tier-specific capability has a shape to grow into; the
    // cost of retaining it is that it reads as an active ladder, which is why this comment says it is
    // not one.
    Task<bool> IsAtLeastAsync(TenantId tenant, ProTier minimumTier, CancellationToken cancellationToken);

    // Is this solo PRACTITIONER (platform actor) currently entitled to AT LEAST the given tier (#4476)?
    Task<bool> IsAtLeastAsync(PlatformActorId actor, ProTier minimumTier, CancellationToken cancellationToken);
}
