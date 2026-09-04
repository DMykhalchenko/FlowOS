// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.Aggregates;

// #5097 — replaces "does the transition's own guard clause mention SettlementKind.Refund" (a regex over
// this file's source, #5084) with compiled metadata an architecture test reads via reflection instead of
// parsing prose. A transition that lands money on the aggregate for the FIRST time — Completed or Accepted
// on a non-refund row — carries this attribute naming the event it raises; a rewording of the guard clause,
// or a comment mentioning "SettlementKind.Refund" above the method, cannot change what reflection reads.
[AttributeUsage(AttributeTargets.Method)]
public sealed class SettlesMoneyInAttribute(Type eventType) : Attribute
{
    public Type EventType { get; } = eventType;
}
