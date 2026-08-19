// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.ValueObjects;

// ADR-0017 — the order's own identity, derived from nothing outside Payments. Distinct from the string a
// provider matches a callback on (Payment.ProviderOrderRef) and from the opaque subject reference a
// booking is known by (Order.SubjectRefs): three identifiers that were one column until #3442.
public readonly record struct OrderId(Guid Value)
{
    public static OrderId New() => new(Guid.NewGuid());
}
