using System.Reflection;

namespace FlowOS.Tests.Architecture.Platform;

/// <summary>
/// The shared half of every scope guard: load the FlowOS assemblies from DISK, and find members BY
/// TYPE rather than by name.
/// </summary>
/// <remarks>
/// Both halves are lessons already paid for in this repo. <c>AppDomain.CurrentDomain.GetAssemblies()</c>
/// returns only what the test process happens to have loaded — which is not the module assemblies — so a
/// scan built on it enumerates nothing and asserts "no violations among none" forever (#2387). And a
/// member named anything other than <c>TenantId</c> is still a TenantId: <c>StudentStudioEdge</c> carried
/// <c>public TenantId StudioId</c> straight through a test named after the invariant it broke.
///
/// It lives here rather than inside one test class because <see cref="PlatformScopeInvariantTests"/> and
/// <see cref="PlatformGlobalScopeTests"/> both need it, and two copies of a scanner is how one of them
/// quietly stops matching what the other checks (#3554).
/// </remarks>
internal static class ScopeMemberScan
{
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

    internal static readonly Assembly[] FlowOsAssemblies = Directory
        .GetFiles(AppContext.BaseDirectory, "FlowOS.*.dll")
        .Select(TryLoad)
        .OfType<Assembly>()
        .ToArray();

    /// <summary>Every concrete type in the FlowOS assemblies assignable to <typeparamref name="TMarker"/>.</summary>
    internal static List<Type> Implementations<TMarker>() =>
        FlowOsAssemblies
            .SelectMany(SafeGetTypes)
            .Where(t => t is { IsInterface: false, IsAbstract: false } && typeof(TMarker).IsAssignableFrom(t))
            .ToList();

    /// <summary>
    /// Every property or field whose TYPE is <typeparamref name="TMember"/> (or its nullable form),
    /// whatever the member happens to be called. Auto-property backing fields are skipped — they are the
    /// property already reported, counted twice.
    /// </summary>
    internal static List<string> MembersOfType<TMember>(Type type)
    {
        static bool Is(Type t) => t == typeof(TMember) || Nullable.GetUnderlyingType(t) == typeof(TMember);

        return
        [
            .. type.GetProperties(Members).Where(p => Is(p.PropertyType)).Select(p => p.Name),
            .. type.GetFields(Members)
                   .Where(f => Is(f.FieldType) && !f.Name.Contains("k__BackingField", StringComparison.Ordinal))
                   .Select(f => f.Name),
        ];
    }

    /// <summary>
    /// True when <paramref name="memberName"/> on <paramref name="type"/> is declared as the NULLABLE
    /// form of <typeparamref name="TMember"/> (<c>TMember?</c>) rather than the bare, mandatory type.
    /// Used to hold a named scope-guard exception to its own premise: an audit-attribution reference is
    /// legitimately absent for most of the aggregate's life, an ownership reference is not, and this is
    /// the one mechanical fact that tells them apart (DEC-142).
    /// </summary>
    internal static bool IsNullableMember<TMember>(Type type, string memberName)
    {
        var memberType = type.GetProperty(memberName, Members)?.PropertyType
                          ?? type.GetField(memberName, Members)?.FieldType;

        return memberType is not null && Nullable.GetUnderlyingType(memberType) == typeof(TMember);
    }

    private static Assembly? TryLoad(string path)
    {
        try { return Assembly.LoadFrom(path); }
        catch (BadImageFormatException) { return null; }
    }

    private static IEnumerable<Type> SafeGetTypes(Assembly assembly)
    {
        try { return assembly.GetTypes(); }
        catch { return []; }
    }
}
