// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Web.Attendance;

// #6777 — EVERY Host account of a studio, where ITenantHostResolver.ResolveHostActorAsync answers with one. A
// recommendation addressed to a studio is for the studio as a whole (#6771 decisions 2 and 6): any host may act on
// it or dismiss it, so every host is told. A separate interface rather than a third member on ITenantHostResolver,
// because that one has a dozen test doubles that would all have to grow a method they never call.
public interface ITenantHostLister
{
    // Ordered by id, so a repeat call lists the same people in the same order. Empty when the studio has no Host
    // account — a studio configuration state, not an error.
    Task<IReadOnlyList<PlatformActorId>> ListHostActorsAsync(TenantId tenantId, CancellationToken cancellationToken);
}
