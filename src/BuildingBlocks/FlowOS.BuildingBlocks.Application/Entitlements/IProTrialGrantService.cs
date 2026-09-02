// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.BuildingBlocks.Application.Entitlements;

// #4901 — the trial starts with an ACT, not with registration: a subject that fails IsProAsync at one of
// the existing Pro gates (Shop/Gamification's ProEntitlementEndpointFilter, connecting an online payment
// provider) calls this before refusing, so the FIRST act that needs Pro is what starts the runway. Lives in
// BuildingBlocks, same as IProEntitlementQuery, so a caller never references Platform internals to reach it.
//
// Idempotent by construction (delegates to GrandfatherProTrialHandler, #3185): a subject that already holds
// ANY subscription — Trialing, Active, PastDue, Suspended or Cancelled — is left untouched, so a lapsed
// trial is NEVER re-granted just because the subject tried the gate again.
public interface IProTrialGrantService
{
    // Grants this STUDIO (tenant) a Pro trial if it has never had a subscription. Returns true iff a trial
    // was newly granted — a caller that gets false still has no entitlement and must refuse the act.
    Task<bool> EnsureTrialAsync(TenantId tenant, CancellationToken cancellationToken);

    // Grants this solo PRACTITIONER (platform actor) a Pro trial if it has never had a subscription.
    Task<bool> EnsureTrialAsync(PlatformActorId actor, CancellationToken cancellationToken);
}
