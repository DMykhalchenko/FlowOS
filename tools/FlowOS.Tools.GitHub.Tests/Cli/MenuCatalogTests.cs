using FlowOS.Tools.GitHub.Cli.Menu;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Cli;

public class MenuCatalogTests
{
    private static MenuCommandSpec Spec(params string[] args)
        => MenuCatalog.All.First(c => c.Args.SequenceEqual(args));

    [Fact]
    public void Build_NumberInput_EmitsFlagAndValue()
    {
        var args = MenuArgBuilder.Build(Spec("work", "start"), new Dictionary<string, string> { ["--issue"] = "440" });
        Assert.Equal(new[] { "work", "start", "--issue", "440" }, args);
    }

    [Fact]
    public void Build_FlagTrue_EmitsBareFlag()
    {
        var args = MenuArgBuilder.Build(Spec("deploy", "build"), new Dictionary<string, string> { ["--dry-run"] = "true" });
        Assert.Equal(new[] { "deploy", "build", "--dry-run" }, args);
    }

    [Fact]
    public void Build_FlagFalse_OmitsFlag()
    {
        var args = MenuArgBuilder.Build(Spec("deploy", "build"), new Dictionary<string, string> { ["--dry-run"] = "false" });
        Assert.Equal(new[] { "deploy", "build" }, args);
    }

    [Fact]
    public void Build_ChoiceAndNumber_DeployBackup()
    {
        var args = MenuArgBuilder.Build(Spec("deploy", "backup"),
            new Dictionary<string, string> { ["--env"] = "production", ["--keep"] = "30" });
        Assert.Equal(new[] { "deploy", "backup", "--env", "production", "--keep", "30" }, args);
    }

    [Fact]
    public void Build_PathAndText_ReleaseEvaluate()
    {
        var args = MenuArgBuilder.Build(Spec("release", "evaluate"),
            new Dictionary<string, string> { ["--snapshot"] = "/s.json", ["--milestone"] = "M5 - Practitioner Platform" });
        Assert.Equal(new[] { "release", "evaluate", "--snapshot", "/s.json", "--milestone", "M5 - Practitioner Platform" }, args);
    }

    [Fact]
    public void Build_EmptyValue_IsSkipped()
    {
        var args = MenuArgBuilder.Build(Spec("release", "evaluate"),
            new Dictionary<string, string> { ["--snapshot"] = "/s.json", ["--milestone"] = "  " });
        Assert.Equal(new[] { "release", "evaluate", "--snapshot", "/s.json" }, args);
    }

    [Fact]
    public void Build_Daemon_PollIntervalAndCheckPrs()
    {
        var args = MenuArgBuilder.Build(Spec("daemon"),
            new Dictionary<string, string> { ["--poll-interval"] = "120", ["--check-prs"] = "true" });
        Assert.Equal(new[] { "daemon", "--poll-interval", "120", "--check-prs" }, args);
    }

    [Fact]
    public void Build_Daemon_CheckPrsOff_OmitsFlag()
    {
        var args = MenuArgBuilder.Build(Spec("daemon"),
            new Dictionary<string, string> { ["--poll-interval"] = "300", ["--check-prs"] = "false" });
        Assert.Equal(new[] { "daemon", "--poll-interval", "300" }, args);
    }

    [Fact]
    public void Catalog_HasDaemonGroup()
        => Assert.Contains("Daemon", MenuCatalog.Groups);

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
