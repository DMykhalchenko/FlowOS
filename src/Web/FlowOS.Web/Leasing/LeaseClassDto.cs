// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Leasing;

// #6328 — one class created under a host lease, as the lease sheet lists it. The charge is the rent charge
// raised for that class, or null when none was: always on a free lease (DEC-096), and on a paid one until
// the rent handler has recorded it. ChargeStatus is RentChargeStatus by name, never Cancelled (a cancelled
// class is not listed at all).
public sealed record LeaseClassDto(Guid SlotId, string Title, DateTimeOffset StartUtc, long? ChargeKopecks, string? ChargeStatus);
