using FlowOS.Tests.Architecture.Web;
using System.Reflection;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Tests.Architecture.Tenancy;

// TRC-PRACTITIONER-CALENDAR-001/TRC-GOOGLE-CALENDAR-001/TRC-INTEGRATIONS-OWNERSHIP-001 (#4417) —
// integration-ownership-blueprint.md's "Privacy and Data Isolation Rules": no studio, including one
// actively collaborating with the practitioner, may see that a personal Google Calendar connection even
// EXISTS. This is a structural claim, not a runtime behaviour one — a content-level test (does query X
// return field Y) would prove the WRONG thing, because it asks nothing about a query nobody wrote yet.
// Distinct from RevokePractitionerIntegrationHandlerTests, which proves the revoke flow itself works;
// this proves the record is unreachable by any OTHER path in the first place.
public sealed class PractitionerIntegrationInvisibleToStudioAdminTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    // Every DbContext in the solution EXCEPT the one PractitionerIntegration is actually mapped in.
    // A studio-facing surface reads through a TenantDbContext (or Platform's own), never through
    // PractitionerDbContext directly — so "no OTHER context can see this entity" is the structural half
    // of "no studio admin can see it".
    [Fact]
    public void NoOtherDbContext_ExposesAPractitionerIntegrationSet()
    {
        var practitionerIntegrationType = typeof(FlowOS.Modules.Practitioner.Domain.Integrations.PractitionerIntegration);
        var offenders = new List<string>();

        foreach (var context in AllDbContextTypes())
        {
            if (context == typeof(FlowOS.Modules.Practitioner.Infrastructure.Persistence.PractitionerDbContext))
                continue;

            foreach (var property in context.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                var propertyType = property.PropertyType;
                var referencesIt = propertyType == practitionerIntegrationType
                    || (propertyType.IsGenericType && propertyType.GetGenericArguments().Contains(practitionerIntegrationType));

                if (referencesIt)
                    offenders.Add($"{context.Name}.{property.Name}");
            }
        }

        Assert.True(
            offenders.Count == 0,
            "These DbContexts expose PractitionerIntegration outside its own module — a studio-facing "
            + $"query path could reach it: {string.Join(", ", offenders)}.");
    }

    // The control for the test above: if the reflection walk found zero DbContexts at all, the assertion
    // would pass vacuously and prove nothing. Named so a walk that silently missed every context — the
    // exact failure mode a control exists to catch — is visible by name, not by a bare count.
    [Fact]
    public void Control_TheWalkActuallyFindsPractitionerDbContext_AndAtLeastOneOtherContext()
    {
        var names = AllDbContextTypes().Select(t => t.Name).ToList();

        Assert.Contains("PractitionerDbContext", names);
        Assert.Contains("IntegrationsDbContext", names);
        Assert.Contains("PlatformDbContext", names);
    }

    // The other half: no Studio-admin-facing Web surface references the type or its repository by NAME,
    // not just by runtime behaviour — a reference that compiles today but is never called is exactly the
    // kind of latent leak a content-only test cannot see. "src/Web/**/Admin/**" is this repo's actual
    // Studio-admin surface (TenantIntegrationAdminEndpoints.cs, TenantAdminEndpoints.cs,
    // StudioSettingsClient.cs all live there).
    [Fact]
    public void NoStudioAdminSurfaceFile_ReferencesPractitionerIntegrationByName()
    {
        var adminDir = Path.Combine(RepoRoot, "src", "Web", "FlowOS.Web", "Admin");
        Assert.True(Directory.Exists(adminDir), $"Expected the Studio-admin surface directory at {adminDir} — the repo layout moved.");

        var offenders = WebSources.Enumerate(adminDir, "*.cs", SearchOption.AllDirectories)
            .Where(file =>
            {
                var content = File.ReadAllText(file);
                return content.Contains("PractitionerIntegration", StringComparison.Ordinal);
            })
            .Select(file => WebSources.Relative(RepoRoot, file))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            $"These Studio-admin surface files reference PractitionerIntegration by name: {string.Join(", ", offenders)} — "
            + "integration-ownership-blueprint.md's Privacy and Data Isolation Rules forbid a studio admin surface from "
            + "even knowing this type exists.");
    }

    private static IReadOnlyList<Type> AllDbContextTypes()
    {
        var contexts = new List<Type>();

        foreach (var assembly in FlowOSAssemblies())
        {
            foreach (var type in Types(assembly))
            {
                if (type.IsClass && !type.IsAbstract && type.IsSubclassOf(typeof(DbContext)))
                    contexts.Add(type);
            }
        }

        return contexts;
    }

    // Walk the reference graph from the Web assembly rather than AppDomain.CurrentDomain.GetAssemblies():
    // the CLR loads assemblies lazily, so the latter returns whatever this test happened to touch first.
    private static IReadOnlyList<Assembly> FlowOSAssemblies()
    {
        var web = typeof(FlowOS.Web.Components.App).Assembly;
        var seen = new Dictionary<string, Assembly> { [web.GetName().Name!] = web };
        var queue = new Queue<Assembly>([web]);

        while (queue.Count > 0)
        {
            foreach (var reference in queue.Dequeue().GetReferencedAssemblies())
            {
                if (reference.Name is null || !reference.Name.StartsWith("FlowOS.", StringComparison.Ordinal))
                    continue;

                if (seen.ContainsKey(reference.Name))
                    continue;

                var loaded = Assembly.Load(reference);
                seen[reference.Name] = loaded;
                queue.Enqueue(loaded);
            }
        }

        return [.. seen.Values];
    }

    private static IEnumerable<Type> Types(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException e)
        {
            return e.Types.Where(t => t is not null)!;
        }
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;

        return dir?.FullName ?? throw new InvalidOperationException("Could not locate repo root (FlowOS.sln) from " + AppContext.BaseDirectory);
    }
}
