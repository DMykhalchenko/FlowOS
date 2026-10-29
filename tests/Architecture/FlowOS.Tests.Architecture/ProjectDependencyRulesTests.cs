using System.Xml.Linq;

namespace FlowOS.Tests.Architecture;

public sealed class ProjectDependencyRulesTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly string[] M1Modules =
    [
        "Attendance", "Booking", "CRM", "Notifications", "Payments", "Scheduling", "Telegram"
    ];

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

    [Theory]
    [MemberData(nameof(M1ModuleNames))]
    public void M1ModuleDomain_DoesNotReferenceInfrastructure(string module)
    {
        var csproj = $"src/Modules/{module}/FlowOS.Modules.{module}.Domain/FlowOS.Modules.{module}.Domain.csproj";
        var references = ReadProjectReferences(csproj);
        Assert.DoesNotContain(references, r => r.Contains("Infrastructure", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [MemberData(nameof(M1ModuleNames))]
    public void M1ModuleApplication_DoesNotReferenceInfrastructure(string module)
    {
        var csproj = $"src/Modules/{module}/FlowOS.Modules.{module}.Application/FlowOS.Modules.{module}.Application.csproj";
        var references = ReadProjectReferences(csproj);
        Assert.DoesNotContain(references, r => r.Contains("Infrastructure", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [MemberData(nameof(M1ModuleNames))]
    public void M1Module_DoesNotReferenceSiblingModules(string module)
    {
        var projects = new[]
        {
            $"src/Modules/{module}/FlowOS.Modules.{module}.Domain/FlowOS.Modules.{module}.Domain.csproj",
            $"src/Modules/{module}/FlowOS.Modules.{module}.Application/FlowOS.Modules.{module}.Application.csproj",
            $"src/Modules/{module}/FlowOS.Modules.{module}.Infrastructure/FlowOS.Modules.{module}.Infrastructure.csproj",
        };

        foreach (var project in projects)
        {
            var references = ReadProjectReferences(project);
            Assert.DoesNotContain(references, r =>
                r.Contains("src/Modules/", StringComparison.OrdinalIgnoreCase)
                && !r.Contains($"/{module}/", StringComparison.OrdinalIgnoreCase)
                && !r.Contains("/BuildingBlocks/", StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void Web_DoesNotReferenceDomainProjects_Directly()
    {
        var references = ReadProjectReferences("src/Web/FlowOS.Web/FlowOS.Web.csproj");
        Assert.DoesNotContain(references, r => r.EndsWith(".Domain.csproj", StringComparison.OrdinalIgnoreCase));
    }

    public static TheoryData<string> M1ModuleNames()
    {
        var data = new TheoryData<string>();
        foreach (var m in M1Modules) data.Add(m);
        return data;
    }

    [Fact]
    public void TelegramApplication_DoesNotReferenceTelegramBotSdk()
    {
        var references = ReadProjectReferences(
            "src/Modules/Telegram/FlowOS.Modules.Telegram.Application/FlowOS.Modules.Telegram.Application.csproj");
        Assert.DoesNotContain(references, r => r.Contains("Telegram.Bot", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void TelegramDomain_DoesNotReferenceApplicationOrInfrastructure()
    {
        var references = ReadProjectReferences(
            "src/Modules/Telegram/FlowOS.Modules.Telegram.Domain/FlowOS.Modules.Telegram.Domain.csproj");
        Assert.DoesNotContain(references, r => r.Contains("Application", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(references, r => r.Contains("Infrastructure", StringComparison.OrdinalIgnoreCase));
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

    private static string Normalize(string projectReference) => projectReference.Replace('\\', '/');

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
