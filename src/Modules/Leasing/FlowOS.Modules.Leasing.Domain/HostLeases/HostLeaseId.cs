// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Leasing.Domain.HostLeases;

// The identity of the grant a RentCharge arose under (DEC-098). The HostLease AGGREGATE itself is
// #4626 and is deliberately not in this change — only its id is, because RentCharge carries it
// (DEC-096: "the lease it arose under") and the two aggregates share this module, so the reference
// is a typed same-module id rather than an opaque ref.
public readonly record struct HostLeaseId(Guid Value)
{
    public static HostLeaseId New() => new(Guid.NewGuid());
    public static HostLeaseId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}
