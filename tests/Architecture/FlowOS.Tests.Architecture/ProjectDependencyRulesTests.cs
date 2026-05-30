using System.Xml.Linq;

namespace FlowOS.Tests.Architecture;

public sealed class ProjectDependencyRulesTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    [Fact]
    public void PlatformDomain_DoesNotReferenceInfrastructure()
    {
        var references = ReadProjectReferences("src/Modules/Platform/FlowOS.Modules.Platform.Domain/FlowOS.Modules.Platform.Domain.csproj");
        Assert.DoesNotContain(references, r => r.Contains("Infrastructure", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void BuildingBlocks_DoesNotReferenceModules()
    {
        var projects = new[]
        {
            "src/BuildingBlocks/FlowOS.BuildingBlocks.Domain/FlowOS.BuildingBlocks.Domain.csproj",
            "src/BuildingBlocks/FlowOS.BuildingBlocks.Application/FlowOS.BuildingBlocks.Application.csproj",
            "src/BuildingBlocks/FlowOS.BuildingBlocks.Infrastructure/FlowOS.BuildingBlocks.Infrastructure.csproj"
        };

        foreach (var project in projects)
        {
            var references = ReadProjectReferences(project);
            Assert.DoesNotContain(references, r => r.Contains("Modules", StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void PlatformModule_DoesNotReferenceOtherModuleProjects()
    {
        var projects = new[]
        {
            "src/Modules/Platform/FlowOS.Modules.Platform.Domain/FlowOS.Modules.Platform.Domain.csproj",
            "src/Modules/Platform/FlowOS.Modules.Platform.Application/FlowOS.Modules.Platform.Application.csproj",
            "src/Modules/Platform/FlowOS.Modules.Platform.Infrastructure/FlowOS.Modules.Platform.Infrastructure.csproj"
        };

        foreach (var project in projects)
        {
            var references = ReadProjectReferences(project);
            Assert.DoesNotContain(references, r => r.Contains("src/Modules/", StringComparison.OrdinalIgnoreCase)
                                                 && !r.Contains("/Platform/", StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void Web_DoesNotReferenceDomainProjects_Directly()
    {
        var references = ReadProjectReferences("src/Web/FlowOS.Web/FlowOS.Web.csproj");

        Assert.DoesNotContain(references, r => r.EndsWith(".Domain.csproj", StringComparison.OrdinalIgnoreCase));
    }

    private static IReadOnlyList<string> ReadProjectReferences(string relativePath)
    {
        var path = Path.Combine(RepoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
        var document = XDocument.Load(path);

        return document
            .Descendants("ProjectReference")
            .Select(node => (string?)node.Attribute("Include"))
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => Normalize(value!))
            .ToArray();
    }

    private static string Normalize(string projectReference)
    {
        return projectReference.Replace('\\', '/');
    }

    private static string FindRepoRoot()
    {
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
            {
                return current;
            }

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
