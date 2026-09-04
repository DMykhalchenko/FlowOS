// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.Aggregates;

// #5097 — the abandonment counterpart of SettlesMoneyInAttribute. Marks a transition that ends an
// attempt with NO money collected: Failed or Expired on Payment, or the attempt-lapsed marker on Order.
// Read via reflection by the architecture tests that assert every such event has a registered
// cancellation/seat-release subscriber, instead of a regex over this file's source.
[AttributeUsage(AttributeTargets.Method)]
public sealed class EndsWithoutMoneyAttribute(Type eventType) : Attribute
{
    public Type EventType { get; } = eventType;
}
