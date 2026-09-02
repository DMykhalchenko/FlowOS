// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Tenancy;

// DEC-109 — an aggregate whose tenant is present for MOST instances but legitimately absent for
// some (e.g. ScheduleSlot: tenant-owned for a studio's own hall, null for a venue-less event) does
// not satisfy ITenantOwned's non-nullable contract, and does not belong in TenantOwnershipCoverageTests'
// DeclaredExceptions either — those are for aggregates that are NEVER tenant-owned. This is the
// third shape: sometimes-tenant-owned. DomainEventOutboxInterceptor reads it so a tenant-owned
// instance's events still carry their real tenant, and only a genuinely tenant-less instance's
// events carry a null one.
public interface INullableTenantOwned
{
    TenantId? TenantId { get; }
}
