using FlowOS.Tools.ContextIndex.Operations;

namespace FlowOS.Tools.ContextIndex.Tests.Operations;

public sealed class BuildModuleGraphOperationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

    public BuildModuleGraphOperationTests() => Directory.CreateDirectory(_root);

    [Fact]
    public void Execute_EmitsCrossModuleEdges_IgnoringBuildingBlocksAndIntraModule()
    {
        // LearningPaths.Infrastructure references a sibling module (Gamification.Application),
        // BuildingBlocks, and its own Domain. Only the sibling edge should be drawn.
        Project("LearningPaths", "Infrastructure",
            @"..\..\..\BuildingBlocks\FlowOS.BuildingBlocks.Domain\FlowOS.BuildingBlocks.Domain.csproj",
            @"..\FlowOS.Modules.LearningPaths.Domain\FlowOS.Modules.LearningPaths.Domain.csproj",
            @"..\..\..\Modules\Gamification\FlowOS.Modules.Gamification.Application.csproj");
        Project("Gamification", "Application");

        var result = new BuildModuleGraphOperation().Execute(new BuildModuleGraphCommand(_root, "Modules"));

        Assert.True(result.IsSuccess, string.Join("; ", result.Errors));
        var d = result.Value!;

        Assert.Contains("graph LR", d);
        Assert.Contains("LearningPaths -->|Infra→App| Gamification", d);  // sibling edge, layer-labelled
        Assert.Contains("Gamification", d);                                // both modules are nodes
        Assert.DoesNotContain("BuildingBlocks", d);                        // shared kernel suppressed
        Assert.DoesNotContain("LearningPaths -->|Infra→Domain| LearningPaths", d); // intra-module suppressed
    }

    [Fact]
    public void Execute_CapturesEdge_ThroughSubSegmentedLayerProject()
    {
        // A deeper project name ("...Application.Contracts") must still resolve to its module + primary
        // layer — otherwise a real cross-module reference is silently dropped from the boundary graph.
        Project("Booking", "Application.Contracts",
            @"..\..\..\Modules\Payments\FlowOS.Modules.Payments.Domain.csproj");
        Project("Payments", "Domain");

        var result = new BuildModuleGraphOperation().Execute(new BuildModuleGraphCommand(_root, "Modules"));

        Assert.True(result.IsSuccess, string.Join("; ", result.Errors));
        Assert.Contains("Booking -->|App→Domain| Payments", result.Value!);
    }

    [Fact]
    public void Execute_EmitsNodesOnly_WhenNoCrossModuleReferences()
    {
        Project("Booking", "Domain");
        Project("Scheduling", "Domain");

        var result = new BuildModuleGraphOperation().Execute(new BuildModuleGraphCommand(_root, "Modules"));

        Assert.True(result.IsSuccess, string.Join("; ", result.Errors));
        var d = result.Value!;

        Assert.Contains("    Booking", d);
        Assert.Contains("    Scheduling", d);
        Assert.DoesNotContain("-->", d);
    }

    [Fact]
    public void Execute_Fails_WhenRootMissing()
    {
        var result = new BuildModuleGraphOperation().Execute(
            new BuildModuleGraphCommand(Path.Combine(_root, "nope"), "X"));

        Assert.True(result.IsFailure);
    }

    private void Project(string module, string layer, params string[] references)
    {
        var dir = Path.Combine(_root, module, $"FlowOS.Modules.{module}.{layer}");
        Directory.CreateDirectory(dir);
        var refs = string.Concat(references.Select(r =>
            $"\n    <ProjectReference Include=\"{r}\" />"));
        File.WriteAllText(
            Path.Combine(dir, $"FlowOS.Modules.{module}.{layer}.csproj"),
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <ItemGroup>{refs}\n  </ItemGroup>\n</Project>\n");
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
