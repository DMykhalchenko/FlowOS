using System.Xml.Linq;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Media;

namespace FlowOS.Tests.Architecture.Media;

/// <summary>
/// Guards ADR-0011 §6: <c>FlowOS.Media</c> is a cross-cutting infrastructure capability, not a
/// bounded context. It must not back-reference any <c>src/Modules/*</c> and must hold no
/// business/scope invariants of its own (it stores/serves bytes; scope is inherited from the
/// owning aggregate). Mirrors PlatformScopeInvariantTests.
/// </summary>
public sealed class MediaCapabilityBoundaryTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    [Fact]
    public void FlowOSMedia_DoesNotReferenceAnyModule()
    {
        var references = ReadProjectReferences("src/Media/FlowOS.Media/FlowOS.Media.csproj");
        Assert.DoesNotContain(references, r => r.Contains("src/Modules/", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void FlowOSMedia_Assembly_DoesNotReferenceAnyModuleAssembly()
    {
        var referenced = typeof(IMediaStore).Assembly.GetReferencedAssemblies();
        Assert.DoesNotContain(referenced, a => a.Name?.Contains("FlowOS.Modules", StringComparison.OrdinalIgnoreCase) == true);
    }

    [Fact]
    public void FlowOSMedia_HoldsNoScopeInvariants()
    {
        var owningTypes = typeof(IMediaStore).Assembly
            .GetTypes()
            .Where(t => typeof(ITenantOwned).IsAssignableFrom(t) || typeof(IPlatformOwned).IsAssignableFrom(t))
            .ToList();

        Assert.True(
            owningTypes.Count == 0,
            "FlowOS.Media must not implement ITenantOwned/IPlatformOwned — it is scope-agnostic " +
            "infrastructure (ADR-0011 §6):\n" + string.Join("\n", owningTypes.Select(t => $"  - {t.FullName}")));
    }

    private static IReadOnlyList<string> ReadProjectReferences(string relativePath)
    {
        var path = Path.Combine(RepoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
        return XDocument.Load(path)
            .Descendants("ProjectReference")
            .Select(node => (string?)node.Attribute("Include"))
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!.Replace('\\', '/'))
            .ToArray();
    }

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;

        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;
            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
