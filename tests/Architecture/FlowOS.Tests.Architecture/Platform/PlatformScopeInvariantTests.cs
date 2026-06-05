using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Tests.Architecture.Platform;

/// <summary>
/// Guards the constitutional invariant: platform-owned aggregates (IPlatformOwned)
/// must never carry a TenantId. Violations mean portable practitioner/studio identity
/// is accidentally scoped to a single tenant — the core of the practitioner-first pivot.
/// See: docs/product/trust-economy.md constitutional invariants, DEC-011, DEC-013.
/// </summary>
public sealed class PlatformScopeInvariantTests
{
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
        var platformOwnedImplementations = AppDomain.CurrentDomain
            .GetAssemblies()
            .SelectMany(SafeGetTypes)
            .Where(t => t is { IsInterface: false, IsAbstract: false }
                     && typeof(IPlatformOwned).IsAssignableFrom(t))
            .ToList();

        var violations = platformOwnedImplementations
            .Where(t => typeof(ITenantOwned).IsAssignableFrom(t))
            .ToList();

        Assert.True(
            violations.Count == 0,
            $"The following types implement both IPlatformOwned and ITenantOwned, " +
            $"which violates the platform-scope invariant (DEC-011, DEC-013):\n" +
            string.Join("\n", violations.Select(t => $"  - {t.FullName}")));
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

    private static IEnumerable<Type> SafeGetTypes(System.Reflection.Assembly assembly)
    {
        try { return assembly.GetTypes(); }
        catch { return []; }
    }
}
