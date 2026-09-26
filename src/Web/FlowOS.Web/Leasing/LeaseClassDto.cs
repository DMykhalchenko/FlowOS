// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Leasing;

// #6328 — one class created under a host lease, as the lease sheet lists it. On a paid lease the charge is the
// rent charge the class was listed from; on a free one both are null (no charge is raised, DEC-096).
// ChargeStatus is RentChargeStatus by name, never Cancelled (a cancelled class is not listed at all).
public sealed record LeaseClassDto(Guid SlotId, string Title, DateTimeOffset StartUtc, long? ChargeKopecks, string? ChargeStatus);
