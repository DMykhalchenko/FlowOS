// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// #3250 (Epic #3237) — a studio's trial-class policy was created or changed. Raised on both Create and
// Set of TenantTrialPolicy so a money-adjacent governance change (who offers a trial, in what mode, at
// what discounted price) leaves an audit trail rather than a silent in-place update.
//
// It carries BOTH the new state and the state it replaced, so the audit is self-contained — a consumer
// reads "from what → to what" off the event and never has to query the prior row (which, by the time the
// outbox drains, already reflects the new state). The Previous* fields are null when the policy is first
// created: there was nothing before it.
//
// It deliberately carries no actor. The command that sets the policy (SetTrialClassPolicyCommand) does
// not capture one today, and the outbox consumer runs after the fact with no user context — so inventing
// an actor here would be a guess. Attributing the human who made the change is a follow-up that must
// thread the actor through the command first.
public sealed record TrialClassPolicySet(
    TenantId TenantId,
    bool Enabled,
    TrialPricingMode Mode,
    long? DiscountedPriceKopecks,
    bool? PreviousEnabled,
    TrialPricingMode? PreviousMode,
    long? PreviousDiscountedPriceKopecks,
    DateTimeOffset OccurredAt);
