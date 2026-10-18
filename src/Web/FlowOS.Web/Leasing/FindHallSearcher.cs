// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components;

namespace FlowOS.Web.Leasing;

/// <summary>Who is searching, read from the session — kept out of the page so the page never asks a role question itself (#2741).</summary>
internal static class FindHallSearcher
{
    public static PlatformActorId? ActorOf(ClaimsPrincipal user)
        => Guid.TryParse(user.FindFirst(FlowClaimTypes.PlatformActorId)?.Value, out var actor) ? new PlatformActorId(actor) : null;

    /// <summary>The studio the person RUNS, and only that one: they dispose of its halls directly, so it is not offered back (owner ruling
    /// 2026-10-18 10:25). A studio where they merely teach is not here and stays in the result.</summary>
    public static IReadOnlyCollection<TenantId> OwnStudiosOf(ClaimsPrincipal user)
        => user.IsInRole(FlowOSRoles.Host) && Guid.TryParse(user.FindFirst(FlowClaimTypes.TenantIdSnakeCase)?.Value, out var tenant)
            ? [new TenantId(tenant)]
            : [];
}
