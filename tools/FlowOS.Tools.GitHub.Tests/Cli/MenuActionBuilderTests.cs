using FlowOS.Tools.GitHub.Cli.Menu;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Cli;

public class MenuActionBuilderTests
{
    [Fact]
    public void WorkStart_BuildsWorkStartWithIssue()
        => Assert.Equal(
            new[] { "work", "start", "--issue", "123" },
            MenuActionBuilder.Build(new MenuSelection(MenuAction.WorkStart, Issue: "123")));

    [Fact]
    public void WorkFinish_BuildsWorkFinishWithIssue()
        => Assert.Equal(
            new[] { "work", "finish", "--issue", "440" },
            MenuActionBuilder.Build(new MenuSelection(MenuAction.WorkFinish, Issue: "440")));

    [Fact]
    public void PrValidate_BuildsPrValidateWithPr()
        => Assert.Equal(
            new[] { "pr", "validate", "--pr", "700" },
            MenuActionBuilder.Build(new MenuSelection(MenuAction.PrValidate, Pr: "700")));

    [Fact]
    public void DeployRun_DryRunByDefault_AppendsDryRunFlag()
        => Assert.Equal(
            new[] { "deploy", "run", "--env", "staging", "--dry-run" },
            MenuActionBuilder.Build(new MenuSelection(MenuAction.DeployRun, Env: "staging", DryRun: true)));

    [Fact]
    public void DeployRun_RealRun_OmitsDryRunFlag()
        => Assert.Equal(
            new[] { "deploy", "run", "--env", "production" },
            MenuActionBuilder.Build(new MenuSelection(MenuAction.DeployRun, Env: "production", DryRun: false)));

    [Fact]
    public void StateExport_AndDriftDetect_BuildBareCommands()
    {
        Assert.Equal(new[] { "state", "export" }, MenuActionBuilder.Build(new MenuSelection(MenuAction.StateExport)));
        Assert.Equal(new[] { "drift", "detect" }, MenuActionBuilder.Build(new MenuSelection(MenuAction.DriftDetect)));
    }

    [Theory]
    [InlineData(MenuAction.DeployRun, true)]
    [InlineData(MenuAction.WorkStart, false)]
    [InlineData(MenuAction.StateExport, false)]
    public void IsOffline_OnlyDeployIsTokenFree(MenuAction action, bool expected)
        => Assert.Equal(expected, MenuActionBuilder.IsOffline(action));

    [Fact]
    public void EveryAction_HasALabel()
    {
        foreach (MenuAction action in Enum.GetValues<MenuAction>())
            Assert.False(string.IsNullOrWhiteSpace(MenuActionBuilder.Label(action)));
    }
}
