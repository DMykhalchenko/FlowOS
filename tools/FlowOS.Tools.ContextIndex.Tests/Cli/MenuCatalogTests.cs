using FlowOS.Tools.ContextIndex.Cli.Menu;

namespace FlowOS.Tools.ContextIndex.Tests.Cli;

public sealed class MenuCatalogTests
{
    private static MenuCommandSpec ByLabel(string label)
        => MenuCatalog.All.First(c => c.Label == label);

    [Fact]
    public void Build_NoInputs_EmitsBareCommand()
    {
        var args = MenuArgBuilder.Build(ByLabel("Build context index"), new Dictionary<string, string>());
        Assert.Equal(new[] { "index", "build" }, args);
    }

    [Fact]
    public void Build_ModuleDiagram_EmitsModuleAndOut()
    {
        var args = MenuArgBuilder.Build(ByLabel("Class diagram (by module)"),
            new Dictionary<string, string> { ["--module"] = "Scheduling", ["--out"] = "d.md" });
        Assert.Equal(new[] { "diagram", "--module", "Scheduling", "--out", "d.md" }, args);
    }

    [Fact]
    public void Build_ModuleDiagram_BlankOut_IsSkipped()
    {
        var args = MenuArgBuilder.Build(ByLabel("Class diagram (by module)"),
            new Dictionary<string, string> { ["--module"] = "Scheduling", ["--out"] = "   " });
        Assert.Equal(new[] { "diagram", "--module", "Scheduling" }, args);
    }

    [Fact]
    public void Build_ModuleGraph_KeepsModulesSubcommand()
    {
        var args = MenuArgBuilder.Build(ByLabel("Module dependency graph"),
            new Dictionary<string, string> { ["--out"] = "m.md" });
        Assert.Equal(new[] { "diagram", "modules", "--out", "m.md" }, args);
    }

    [Fact]
    public void Catalog_HasDiagramGroup()
        => Assert.Contains("Diagram", MenuCatalog.Groups);

    [Fact]
    public void Catalog_EveryEntryIsWellFormed()
    {
        Assert.NotEmpty(MenuCatalog.All);
        foreach (var spec in MenuCatalog.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(spec.Group));
            Assert.False(string.IsNullOrWhiteSpace(spec.Label));
            Assert.NotEmpty(spec.Args);
            Assert.All(spec.Args, a => Assert.False(string.IsNullOrWhiteSpace(a)));
            foreach (var input in spec.Inputs)
            {
                Assert.StartsWith("--", input.Flag);
                Assert.False(string.IsNullOrWhiteSpace(input.Prompt));
                if (input.Kind == MenuInputKind.Choice)
                    Assert.NotNull(input.Choices);
            }
        }
    }

    [Fact]
    public void Catalog_GroupsAreDistinctAndNonEmpty()
    {
        Assert.NotEmpty(MenuCatalog.Groups);
        Assert.Equal(MenuCatalog.Groups.Count, MenuCatalog.Groups.Distinct().Count());
    }

    [Fact]
    public void Catalog_LabelsAreUniqueWithinEachGroup()
    {
        foreach (var group in MenuCatalog.Groups)
        {
            var labels = MenuCatalog.All.Where(c => c.Group == group).Select(c => c.Label).ToList();
            Assert.Equal(labels.Count, labels.Distinct().Count());
        }
    }
}
