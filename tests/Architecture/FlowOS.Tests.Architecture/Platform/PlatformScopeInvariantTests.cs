using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Tests.Architecture.Platform;

/// <summary>
/// Guards the constitutional invariant: platform-owned aggregates (IPlatformOwned)
/// must never carry a TenantId. Violations mean portable practitioner/studio identity
/// is accidentally scoped to a single tenant — the core of the practitioner-first pivot.
/// See: docs/product/trust-economy.md constitutional invariants, DEC-011 (only its InstructorAssignment part is DEC-031's), DEC-013.
///
/// Until #2387 this summary described an invariant the file below did NOT enforce — see
/// PlatformOwned_Implementations_MustNotCarry_ATenantId for what was missing and why it mattered.
/// </summary>
public sealed class PlatformScopeInvariantTests
{
    // #2387 — THE SCAN SAW NOTHING, AND SO IT PASSED.
    //
    // Both structural tests here used `AppDomain.CurrentDomain.GetAssemblies()`, which returns only the
    // assemblies already LOADED into the test process. The module assemblies are never loaded — nothing in
    // this file references a type from them — so the scan enumerated **zero** IPlatformOwned aggregates and
    // asserted "no violations among none" for as long as it has existed. Green forever, guarding nothing.
    //
    // `DomainEventOutboxGuardTests` had already learned this and says so in its own comment ("an empty set
    // PASSES. That is the same shape of lie this whole epic is about"). This file never got the message. So:
    // load the assemblies from disk, and make every scan below assert that it FOUND something to check.
    // The loader and the by-TYPE member scan moved to ScopeMemberScan in #3554, so this file and
    // PlatformGlobalScopeTests cannot drift apart on what counts as carrying a TenantId.
    private static List<Type> PlatformOwnedAggregates()
    {
        var types = ScopeMemberScan.Implementations<IPlatformOwned>();

        // The assertion that makes every other assertion in this file mean something.
        Assert.True(types.Count > 0, "Found NO IPlatformOwned aggregates to check — the scan is not scanning, "
                                   + "and every guard built on it is passing over an empty set (#2387).");
        return types;
    }

    [Fact]
    public void IPlatformOwned_ExposesActorId_AndNotTenantId()
    {
        var type = typeof(IPlatformOwned);

        var actorIdProperty = type.GetProperty(nameof(IPlatformOwned.ActorId));
        Assert.NotNull(actorIdProperty);
        Assert.Equal(typeof(PlatformActorId), actorIdProperty!.PropertyType);

        var tenantIdProperty = type.GetProperty(nameof(ITenantOwned.TenantId));
        Assert.Null(tenantIdProperty);
    }

    [Fact]
    public void IPlatformOwned_IsNotAssignableFrom_ITenantOwned()
    {
        Assert.False(typeof(ITenantOwned).IsAssignableTo(typeof(IPlatformOwned)));
        Assert.False(typeof(IPlatformOwned).IsAssignableTo(typeof(ITenantOwned)));
    }

    [Fact]
    public void PlatformOwned_Implementations_MustNotImplement_ITenantOwned()
    {
        var platformOwnedImplementations = PlatformOwnedAggregates();

        var violations = platformOwnedImplementations
            .Where(t => typeof(ITenantOwned).IsAssignableFrom(t))
            .ToList();

        Assert.True(
            violations.Count == 0,
            $"The following types implement both IPlatformOwned and ITenantOwned, " +
            $"which violates the platform-scope invariant (DEC-011, DEC-013):\n" +
            string.Join("\n", violations.Select(t => $"  - {t.FullName}")));
    }

    /// <summary>
    /// The invariant this file's own summary states — "platform-owned aggregates must never CARRY a
    /// TenantId" — was not enforced by anything (#2387).
    ///
    /// `IPlatformOwned_ExposesActorId_AndNotTenantId` inspects `typeof(IPlatformOwned)` — the INTERFACE's own
    /// declaration. It asserts that the interface declares `ActorId` and does not declare `TenantId`, which is
    /// a fact about a file nobody was editing: it cannot fail unless someone changes the interface itself, and
    /// it says nothing whatsoever about any aggregate.
    ///
    /// `PlatformOwned_Implementations_MustNotImplement_ITenantOwned` does scan implementations — but only for
    /// the INTERFACE. An aggregate that simply holds a `TenantId`-typed property, without implementing
    /// `ITenantOwned`, sails through both.
    ///
    /// And one does. `StudentStudioEdge` is `IPlatformOwned` and carries `public TenantId StudioId` — a
    /// platform-owned relationship pinned to a single tenant, which is precisely the thing DEC-011/DEC-013
    /// forbid, sitting in production while a test named after the invariant reported green.
    ///
    /// So: scan for the TYPE, not for the name and not for the interface. The one known violation is declared
    /// below, with the issue that will remove it — a violation you can see is a different thing from one you
    /// cannot.
    /// </summary>
    [Fact]
    public void PlatformOwned_Implementations_MustNotCarry_ATenantId()
    {
        // #2650 — EMPTY, and that is the result.
        //
        // `StudentStudioEdge` was the ONE platform-owned aggregate carrying a TenantId — a portable identity
        // pinned to a single tenant, which is exactly what DEC-011/DEC-013 forbid. It was declared here in
        // #2387 so the breach was at least visible while the identity question was open.
        //
        // ADR-0016 answered it (owner: «актор — человек»), the studio leg converged onto FollowEdge's
        // scope-polymorphic FollowedRef — a REFERENCE, not a TenantId — and the aggregate is gone. The list an
        // allowlist is supposed to shrink to is this one.
        var declaredExceptions = new HashSet<string>(StringComparer.Ordinal);

        var violations = PlatformOwnedAggregates()
            .Where(t => !declaredExceptions.Contains(t.FullName ?? string.Empty))
            .Select(t => (Type: t, Carriers: ScopeMemberScan.MembersOfType<TenantId>(t)))
            .Where(x => x.Carriers.Count > 0)
            .ToList();

        Assert.True(
            violations.Count == 0,
            "A platform-owned aggregate must not carry a TenantId — portable identity pinned to one tenant is "
            + "exactly what DEC-011/DEC-013 forbid. Naming the property something other than 'TenantId' does not "
            + "make it not a TenantId:"
            + Environment.NewLine
            + string.Join(Environment.NewLine, violations.Select(v => $"  - {v.Type.FullName}: {string.Join(", ", v.Carriers)}")));
    }

    [Fact]
    public void PlatformActorId_IsValueType_AndImmutable()
    {
        var type = typeof(PlatformActorId);

        Assert.True(type.IsValueType, $"{type.Name} must be a value type (record struct).");

        // init-only setters are acceptable on value types; exclude them.
        var mutableProperties = type
            .GetProperties()
            .Where(p => p.CanWrite
                     && p.SetMethod?.IsPublic == true
                     && !p.SetMethod.ReturnParameter.GetRequiredCustomModifiers()
                           .Contains(typeof(System.Runtime.CompilerServices.IsExternalInit)))
            .ToList();

        Assert.True(
            mutableProperties.Count == 0,
            $"{type.Name} has public mutable properties: " +
            string.Join(", ", mutableProperties.Select(p => p.Name)));
    }
}
