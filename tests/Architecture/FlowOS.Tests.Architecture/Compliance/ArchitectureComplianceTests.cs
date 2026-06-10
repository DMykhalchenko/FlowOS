using System.Xml.Linq;

namespace FlowOS.Tests.Architecture.Compliance;

/// <summary>
/// Validates FlowOS architecture compliance rules across all modules.
/// Rules: AGENTS.md §Architecture Rules, docs/architecture/module-boundaries.md,
/// docs/architecture/solution-structure.md.
///
/// Violations are reported with remediation guidance so findings are actionable
/// without opening source files.
/// </summary>
public sealed class ArchitectureComplianceTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    // Auto-discovered: every sub-directory of src/Modules/ that contains
    // the standard Domain/Application/Infrastructure layer projects.
    private static readonly IReadOnlyList<string> AllModules = DiscoverModules();

    public static TheoryData<string> AllModuleNames()
    {
        var data = new TheoryData<string>();
        foreach (var m in AllModules) data.Add(m);
        return data;
    }

    // ── Rule 1: Domain layer must not reference Infrastructure ──────────────

    [Theory]
    [MemberData(nameof(AllModuleNames))]
    public void ModuleDomain_DoesNotReferenceInfrastructure(string module)
    {
        var csproj = ModuleCsproj(module, "Domain");
        var violations = ReferencesMatching(csproj, r => r.Contains("Infrastructure", StringComparison.OrdinalIgnoreCase));

        Assert.True(violations.Count == 0,
            $"[ARCH-001] {module}.Domain references Infrastructure layer: " +
            string.Join(", ", violations) +
            "\nRemediation: Domain must be pure. Remove the reference and move infrastructure-dependent code to the Infrastructure layer or expose it through an abstraction in Application.");
    }

    // ── Rule 2: Application layer must not reference Infrastructure ─────────

    [Theory]
    [MemberData(nameof(AllModuleNames))]
    public void ModuleApplication_DoesNotReferenceInfrastructure(string module)
    {
        var csproj = ModuleCsproj(module, "Application");
        var violations = ReferencesMatching(csproj, r => r.Contains("Infrastructure", StringComparison.OrdinalIgnoreCase));

        Assert.True(violations.Count == 0,
            $"[ARCH-002] {module}.Application references Infrastructure layer: " +
            string.Join(", ", violations) +
            "\nRemediation: Application orchestrates; Infrastructure implements. Depend on abstractions (interfaces in Application or BuildingBlocks), not concrete infrastructure projects.");
    }

    // ── Rule 3: Modules must not reference sibling modules directly ─────────

    [Theory]
    [MemberData(nameof(AllModuleNames))]
    public void ModuleDomain_DoesNotReferenceSiblingModules(string module)
    {
        var csproj = ModuleCsproj(module, "Domain");
        var violations = SiblingModuleReferences(csproj, module);

        Assert.True(violations.Count == 0,
            $"[ARCH-003] {module}.Domain references sibling modules: " +
            string.Join(", ", violations) +
            "\nRemediation: Cross-module communication must go through domain events or explicit BuildingBlocks contracts — never direct project references. See: docs/architecture/module-boundaries.md.");
    }

    [Theory]
    [MemberData(nameof(AllModuleNames))]
    public void ModuleApplication_DoesNotReferenceSiblingModules(string module)
    {
        var csproj = ModuleCsproj(module, "Application");
        var violations = SiblingModuleReferences(csproj, module);

        Assert.True(violations.Count == 0,
            $"[ARCH-003] {module}.Application references sibling modules: " +
            string.Join(", ", violations) +
            "\nRemediation: Cross-module communication must go through domain events or explicit BuildingBlocks contracts. See: docs/architecture/module-boundaries.md.");
    }

    [Theory]
    [MemberData(nameof(AllModuleNames))]
    public void ModuleInfrastructure_DoesNotReferenceSiblingModuleDomainOrApplication(string module)
    {
        var csproj = ModuleCsproj(module, "Infrastructure");
        var violations = ReferencesMatching(csproj, r =>
            r.Contains("src/Modules/", StringComparison.OrdinalIgnoreCase)
            && !r.Contains($"/{module}/", StringComparison.OrdinalIgnoreCase)
            && !r.Contains("/BuildingBlocks/", StringComparison.OrdinalIgnoreCase)
            && (r.Contains(".Domain", StringComparison.OrdinalIgnoreCase)
                || r.Contains(".Application", StringComparison.OrdinalIgnoreCase)));

        Assert.True(violations.Count == 0,
            $"[ARCH-003] {module}.Infrastructure references another module's Domain or Application: " +
            string.Join(", ", violations) +
            "\nRemediation: Infrastructure may only depend on its own Domain/Application and on BuildingBlocks. Shared infrastructure contracts belong in BuildingBlocks.");
    }

    // ── Rule 4: Web host must not reference Domain projects directly ────────

    [Fact]
    public void Web_DoesNotReferenceAnyModuleDomain_Directly()
    {
        var csproj = Path.Combine("src", "Web", "FlowOS.Web", "FlowOS.Web.csproj");
        var violations = ReferencesMatching(csproj, r =>
            r.Contains("src/Modules/", StringComparison.OrdinalIgnoreCase)
            && r.EndsWith(".Domain.csproj", StringComparison.OrdinalIgnoreCase));

        Assert.True(violations.Count == 0,
            $"[ARCH-004] FlowOS.Web references Domain projects directly: " +
            string.Join(", ", violations) +
            "\nRemediation: The Web composition root must depend only on Application and Infrastructure projects. Domain types are surfaced via Application DTOs/contracts.");
    }

    // ── Rule 5: BuildingBlocks must not reference module projects ───────────

    [Theory]
    [InlineData("FlowOS.BuildingBlocks.Domain")]
    [InlineData("FlowOS.BuildingBlocks.Application")]
    [InlineData("FlowOS.BuildingBlocks.Infrastructure")]
    public void BuildingBlocks_DoesNotReferenceModules(string project)
    {
        var csproj = Path.Combine("src", "BuildingBlocks", project, $"{project}.csproj");
        var violations = ReferencesMatching(csproj, r => r.Contains("src/Modules/", StringComparison.OrdinalIgnoreCase));

        Assert.True(violations.Count == 0,
            $"[ARCH-005] {project} references module projects: " +
            string.Join(", ", violations) +
            "\nRemediation: BuildingBlocks are the shared kernel — primitives and cross-cutting contracts only. Reverse the dependency: modules reference BuildingBlocks, never the other way around.");
    }

    // ── Rule 6: Every module must have all three standard layers ────────────

    [Theory]
    [MemberData(nameof(AllModuleNames))]
    public void Module_HasAllThreeLayers(string module)
    {
        var missing = new List<string>();
        foreach (var layer in new[] { "Domain", "Application", "Infrastructure" })
        {
            var csproj = Path.Combine(RepoRoot,
                Path.Combine("src", "Modules", module, $"FlowOS.Modules.{module}.{layer}", $"FlowOS.Modules.{module}.{layer}.csproj"));
            if (!File.Exists(csproj))
                missing.Add(layer);
        }

        Assert.True(missing.Count == 0,
            $"[ARCH-006] Module '{module}' is missing layers: {string.Join(", ", missing)}. " +
            "\nRemediation: Every bounded-context module must have Domain, Application, and Infrastructure projects. Create the missing layer(s) following the template in docs/architecture/solution-structure.md.");
    }

    // ── Helpers ─────────────────────────────────────────────────────────────

    private IReadOnlyList<string> ReferencesMatching(string relativeCsproj, Func<string, bool> predicate)
    {
        var path = Path.Combine(RepoRoot, relativeCsproj.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(path))
            return [];

        return XDocument.Load(path)
            .Descendants("ProjectReference")
            .Select(n => Normalize((string?)n.Attribute("Include") ?? string.Empty))
            .Where(predicate)
            .ToList();
    }

    private IReadOnlyList<string> SiblingModuleReferences(string relativeCsproj, string module)
        => ReferencesMatching(relativeCsproj, r =>
            r.Contains("src/Modules/", StringComparison.OrdinalIgnoreCase)
            && !r.Contains($"/{module}/", StringComparison.OrdinalIgnoreCase)
            && !r.Contains("/BuildingBlocks/", StringComparison.OrdinalIgnoreCase));

    private static string ModuleCsproj(string module, string layer)
        => Path.Combine("src", "Modules", module,
            $"FlowOS.Modules.{module}.{layer}",
            $"FlowOS.Modules.{module}.{layer}.csproj");

    private static string Normalize(string path) => path.Replace('\\', '/');

    private static IReadOnlyList<string> DiscoverModules()
    {
        var modulesRoot = Path.Combine(RepoRoot, "src", "Modules");
        return Directory.GetDirectories(modulesRoot)
            .Select(Path.GetFileName)
            .Where(name => name is not null)
            .Cast<string>()
            .Order(StringComparer.Ordinal)
            .ToList();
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
