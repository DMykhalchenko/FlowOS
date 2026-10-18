using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Tests.Architecture.Platform;

namespace FlowOS.Tests.Architecture.Tenancy;

/// <summary>
/// Guards the AGENTS.md hard invariant: "every entity and aggregate must implement ITenantOwned" —
/// or, for the recorded exceptions, IPlatformOwned instead.
///
/// #4649 — LeasedHostGrant carried a real <c>TenantId</c> property and implemented neither interface,
/// and shipped unflagged. <see cref="FlowOS.Tests.Architecture.Platform.PlatformScopeInvariantTests"/>
/// only ever scanned types that already implement IPlatformOwned, so a type implementing NEITHER
/// interface was invisible to it — the same blind spot #2387 found and fixed for the platform-owned
/// direction, unfixed on this one.
///
/// So this scans by TYPE, not by interface: every concrete domain-layer class carrying a
/// <c>TenantId</c>-typed member must implement <see cref="ITenantOwned"/> or
/// <see cref="IPlatformOwned"/>. Domain event records are excluded — a record carrying a TenantId
/// (e.g. HallCreated) documents what happened, it does not claim to BE the tenant-owned resource.
/// </summary>
public sealed class TenantOwnershipCoverageTests
{
    private static List<Type> DomainTypesCarryingTenantId()
    {
        var domainTypes = ScopeMemberScan.FlowOsAssemblies
            .Where(a => (a.GetName().Name ?? string.Empty).Contains(".Domain", StringComparison.Ordinal))
            .SelectMany(a =>
            {
                try { return a.GetTypes(); }
                catch { return []; }
            })
            .Where(t => t is { IsClass: true, IsAbstract: false } && t.GetProperty("EqualityContract",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance) is null)
            .ToList();

        Assert.True(domainTypes.Count > 0, "Found NO domain-layer classes to check — the scan is not "
                                          + "scanning, and every guard built on it is passing over an empty set.");

        var carriers = domainTypes
            .Where(t => ScopeMemberScan.MembersOfType<TenantId>(t).Count > 0)
            .ToList();

        Assert.True(carriers.Count > 0, "Found NO domain-layer classes carrying a TenantId member — this "
                                       + "scan's premise (some do) no longer holds, check it before trusting it.");
        return carriers;
    }

    // Two declared exceptions, neither a violation of the invariant the test enforces:
    //
    //  - Tenant: its TenantId-typed `Id` IS the tenant's own identity — the aggregate that DEFINES a
    //    tenant does not "belong to" one the way a tenant-owned resource does.
    //  - FlowOSUser: `TenantId` is explicitly nullable — null for platform-scoped users (PlatformOwner,
    //    PlatformAdmin), non-null for studio users — the same "may be a platform actor instead" shape
    //    DEC-011 (only its InstructorAssignment part is DEC-031's) already carves out for PractitionerProfile. It also extends ASP.NET's
    //    IdentityUser<Guid>, so it cannot satisfy ITenantOwned's non-nullable TenantId contract as-is.
    //    (ScheduleSlot is the same nullable shape (DEC-109/#4952) but is NOT listed here — it
    //    implements INullableTenantOwned instead, checked directly below, which is the shape's
    //    proper home rather than a per-type name exception.)
    private static readonly HashSet<string> DeclaredExceptions = new(StringComparer.Ordinal)
    {
        "FlowOS.Modules.Platform.Domain.Tenants.Tenant",
        "FlowOS.Modules.Platform.Domain.Identity.FlowOSUser",
    };

    [Fact]
    public void TenantId_CarryingDomainTypes_ImplementITenantOwned_OrIPlatformOwned()
    {
        var violations = DomainTypesCarryingTenantId()
            .Where(t => !DeclaredExceptions.Contains(t.FullName ?? string.Empty))
            .Where(t => !typeof(ITenantOwned).IsAssignableFrom(t)
                     && !typeof(IPlatformOwned).IsAssignableFrom(t)
                     && !typeof(INullableTenantOwned).IsAssignableFrom(t))
            .ToList();

        Assert.True(
            violations.Count == 0,
            "The following domain-layer types carry a TenantId-typed member but implement neither "
            + "ITenantOwned, IPlatformOwned, nor INullableTenantOwned (AGENTS.md hard invariant):\n"
            + string.Join("\n", violations.Select(t => $"  - {t.FullName}")));
    }
}
