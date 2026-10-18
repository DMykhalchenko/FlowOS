using System.Reflection;
using System.Runtime.CompilerServices;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Tests.Architecture.Platform.ReadPathFixtures.Inside.Application.PlatformAdmin;
using Xunit;

namespace FlowOS.Tests.Architecture.Platform;

/// <summary>
/// ADR-0022 §3 (#5971): the tenant-filter bypass exists only under <c>Application/PlatformAdmin/</c>.
/// </summary>
/// <remarks>
/// <para>FlowOS has no EF global query filters (measured 2026-09-21: <c>HasQueryFilter</c> and
/// <c>IgnoreQueryFilters</c> each appear in 0 files under <c>src/</c>), so "bypassing the filter" today means
/// WRITING A QUERY THAT SPANS TENANTS. A test cannot see an omitted predicate — the ADR is explicit that
/// detecting one statically is not attempted — so this guard holds the SEAM instead: a cross-tenant
/// repository carries <see cref="CrossTenantReadAttribute"/>, and only a type in an
/// <c>Application.PlatformAdmin</c> namespace may depend on one.</para>
///
/// <para><b>Neither guard has a real subject yet, and that is stated, not hidden.</b> The first
/// <c>PlatformAdmin/</c> folders arrive with #5978 and #5879. What stops an empty guard from passing forever
/// (#2387 — a scan that enumerated nothing was green for years) is that every scan first asserts it FOUND
/// types or files to look at, and that each rule is shown to FAIL against a violation built for the purpose.
/// The acceptance in the ADR — "the test is shown to fail against a deliberately added violation before it is
/// trusted" — is the <c>Detects*</c> tests below: same code path, synthetic input.</para>
/// </remarks>
public sealed class PlatformAdminReadPathGuardTests
{
    private const string AllowedNamespaceMarker = ".Application.PlatformAdmin";

    // ---- rule 1: who may depend on a [CrossTenantRead] repository

    [Fact]
    public void OnlyPlatformAdminTypes_DependOnACrossTenantRepository()
    {
        var candidates = ScopeMemberScan.FlowOsAssemblies
            .Where(a => a.GetName().Name?.Contains(".Tests", StringComparison.Ordinal) == false)
            .SelectMany(Types)
            .ToList();

        // The assertion that makes the rest mean something (#2387). A floor, not a count: it must only be
        // large enough that "the module assemblies were not loaded" cannot pass.
        Assert.True(
            candidates.Count > 500,
            $"Scanned only {candidates.Count} FlowOS types — the module assemblies are not being loaded, and "
            + "a guard over nothing passes.");
        Assert.Contains(candidates, t => t.Namespace?.StartsWith("FlowOS.Modules.Platform.Application", StringComparison.Ordinal) == true);

        var violations = Violations(candidates);

        Assert.True(
            violations.Count == 0,
            "A cross-tenant repository ([CrossTenantRead]) may only be depended on from an Application/PlatformAdmin/ "
            + "namespace, where the operator context and the read-audit entry are owed (ADR-0022 §3):"
            + Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void Detects_ADependencyOnACrossTenantRepository_FromOutsidePlatformAdmin()
    {
        var violations = Violations([typeof(GuardFixtures.Outside.Reader), typeof(GuardFixtures.Outside.ReturnsIt)]);

        Assert.Equal(2, violations.Count);
        Assert.All(violations, v => Assert.Contains(nameof(GuardFixtures.ICrossTenantThings), v, StringComparison.Ordinal));
    }

    [Fact]
    public void Allows_ADependencyOnACrossTenantRepository_FromWithinPlatformAdmin()
        => Assert.Empty(Violations([typeof(AllowedReader)]));

    [Fact]
    public void Detects_AMethodLevelMarker_ThroughItsDeclaringInterface()
        => Assert.Single(Violations([typeof(GuardFixtures.Outside.ReadsMethodMarked)]));

    [Fact]
    public void DoesNotFlag_AnInterfaceWithNoMarker()
        => Assert.Empty(Violations([typeof(GuardFixtures.Outside.ReadsUnmarked)]));

    // ---- rule 2: IgnoreQueryFilters lives only under Application/PlatformAdmin/

    [Fact]
    public void IgnoreQueryFilters_AppearsNowhereOutsidePlatformAdmin()
    {
        var files = SourceFiles().ToList();

        // Non-empty AND able to say yes: a scan that read no files, or whose pattern matched nothing it
        // could ever match, is the same green as a clean tree. ITenantOwned is the control — it is in the
        // tree by DEC-011 (only its InstructorAssignment part is DEC-031's)'s own design (ADR-0022 counted 68 files), so the reader demonstrably reads.
        Assert.True(files.Count > 200, $"Read only {files.Count} source files — the scan is not reading src/.");
        Assert.True(
            files.Count(f => f.Text.Contains("ITenantOwned", StringComparison.Ordinal)) > 10,
            "The control token ITenantOwned was not found — the reader is not reading the sources it thinks it is.");

        var violations = FilesUsingIgnoreQueryFilters(files);

        Assert.True(
            violations.Count == 0,
            "IgnoreQueryFilters may appear only under <Project>.Application/PlatformAdmin/ (ADR-0022 §3). Vacuously true "
            + "today; it bites the day an EF query filter is introduced:"
            + Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void Detects_IgnoreQueryFilters_OutsidePlatformAdmin_AndAllowsItInside()
    {
        var violations = FilesUsingIgnoreQueryFilters(
        [
            ("src/Modules/Booking/FlowOS.Modules.Booking.Infrastructure/BookingRepository.cs", "db.Bookings.IgnoreQueryFilters()"),
            ("src/Modules/Platform/FlowOS.Modules.Platform.Application/PlatformAdmin/StudioReader.cs", "db.Tenants.IgnoreQueryFilters()"),
            ("src/Modules/Platform/FlowOS.Modules.Platform.Application/Tenants/Plain.cs", "db.Tenants.Where(x => true)"),
        ]);

        var only = Assert.Single(violations);
        Assert.Contains("BookingRepository.cs", only, StringComparison.Ordinal);
    }

    // ---- the checks themselves

    private static List<string> Violations(IEnumerable<Type> candidates)
    {
        var crossTenant = candidates.Concat(ReferencedFixtureTypes(candidates))
            .Where(IsCrossTenant)
            .ToHashSet();

        var found = new List<string>();
        foreach (var type in candidates)
        {
            if (type.Namespace?.Contains(AllowedNamespaceMarker, StringComparison.Ordinal) == true)
                continue;

            foreach (var referenced in ReferencedTypes(type).Where(crossTenant.Contains).Distinct())
            {
                if (referenced != type)
                    found.Add($"  - {type.FullName} depends on {referenced.FullName}");
            }
        }

        return found;
    }

    // A marked interface referenced by a candidate but not itself among the candidates (the fixtures' marked
    // interfaces are nested in the test assembly) still has to be recognised as cross-tenant.
    private static IEnumerable<Type> ReferencedFixtureTypes(IEnumerable<Type> candidates)
        => candidates.SelectMany(ReferencedTypes).Distinct();

    private static bool IsCrossTenant(Type type)
        => type.IsInterface
           && (type.GetCustomAttribute<CrossTenantReadAttribute>() is not null
               || type.GetMethods().Any(m => m.GetCustomAttribute<CrossTenantReadAttribute>() is not null));

    // What a type DEPENDS ON, as reflection can see it: constructor parameters (how DI hands a repository to
    // a handler), fields, properties, and method signatures — generic arguments unwrapped, so Task<IFoo> and
    // IEnumerable<IFoo> count. Method BODIES are out of reach, which is the same limit the ADR accepts.
    private static IEnumerable<Type> ReferencedTypes(Type type)
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
            | BindingFlags.Static | BindingFlags.DeclaredOnly;

        var direct = type.GetConstructors(all).SelectMany(c => c.GetParameters().Select(p => p.ParameterType))
            .Concat(type.GetFields(all).Select(f => f.FieldType))
            .Concat(type.GetProperties(all).Select(p => p.PropertyType))
            .Concat(type.GetMethods(all).Where(m => !m.IsSpecialName).SelectMany(m =>
                m.GetParameters().Select(p => p.ParameterType).Append(m.ReturnType)));

        return direct.SelectMany(Unwrap);
    }

    private static IEnumerable<Type> Unwrap(Type type)
    {
        if (type.IsByRef || type.IsArray || type.IsPointer)
            return type.GetElementType() is { } element ? Unwrap(element) : [];

        return type.IsGenericType
            ? type.GetGenericArguments().SelectMany(Unwrap).Append(type.GetGenericTypeDefinition())
            : [type];
    }

    private static IEnumerable<Type> Types(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes().Where(t => t.GetCustomAttribute<CompilerGeneratedAttribute>() is null);
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.OfType<Type>();
        }
    }

    private static List<string> FilesUsingIgnoreQueryFilters(IEnumerable<(string Path, string Text)> files)
        => files
            .Where(f => f.Text.Contains("IgnoreQueryFilters", StringComparison.Ordinal))
            // The folder is "<Project>.Application/PlatformAdmin/" (FlowOS.Modules.Platform.Application/PlatformAdmin/) — the
            // segment is the project name ending in ".Application", never a bare "Application".
            .Where(f => !f.Path.Replace('\\', '/').Contains(".Application/PlatformAdmin/", StringComparison.Ordinal))
            .Select(f => $"  - {f.Path}")
            .ToList();

    private static IEnumerable<(string Path, string Text)> SourceFiles()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "FlowOS.sln")))
            root = root.Parent;

        Assert.True(root is not null, "Could not find FlowOS.sln above the test binaries — the repo root is unknown.");

        var src = Path.Combine(root!.FullName, "src");
        return Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(p => (Path.GetRelativePath(root.FullName, p), File.ReadAllText(p)));
    }
}

// Built for the guard to be run against, never scanned as part of the real assemblies (the test assembly is
// excluded from the first rule's candidate set). Namespaces matter: Inside carries the allowed marker.
internal static class GuardFixtures
{
    [CrossTenantRead]
    internal interface ICrossTenantThings { Task<int> CountAsync(); }

    internal interface IMethodMarked
    {
        [CrossTenantRead]
        Task<int> SpanTenantsAsync();
    }

    internal interface IUnmarked { Task<int> OneStudioAsync(); }

    internal static class Outside
    {
        internal sealed class Reader(ICrossTenantThings things) { public ICrossTenantThings Things { get; } = things; }
        internal sealed class ReturnsIt { public Task<IEnumerable<ICrossTenantThings>> Get() => throw new NotSupportedException(); }
        internal sealed class ReadsMethodMarked(IMethodMarked marked) { public IMethodMarked Marked { get; } = marked; }
        internal sealed class ReadsUnmarked(IUnmarked unmarked) { public IUnmarked Unmarked { get; } = unmarked; }
    }

}
