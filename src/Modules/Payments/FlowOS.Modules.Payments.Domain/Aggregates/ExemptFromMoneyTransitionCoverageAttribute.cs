// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.Aggregates;

// #5097 — required on every public void transition that carries neither SettlesMoneyInAttribute nor
// EndsWithoutMoneyAttribute, so a new transition that is neither attributed nor exempted fails a
// completeness check loudly. Without this, a transition wrongly left unattributed and a subscriber
// wrongly left unregistered shrink both derived surfaces together and the coverage guards pass
// vacuously — the residual risk MembershipCancellationCoversEveryAbandonmentEventTests' remarks named
// as standing on nothing but four hard-coded names.
[AttributeUsage(AttributeTargets.Method)]
public sealed class ExemptFromMoneyTransitionCoverageAttribute(string reason) : Attribute
{
    public string Reason { get; } = reason;
}
