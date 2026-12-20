namespace FlowOS.Tests.Architecture.Web;

// #13054 — a list page and the panel beside it are one page from 1024px: the sheet's transparent scrim must not take the click meant for a row, a tab or a head key.
public sealed class SheetBesideListGuardTests
{
    private static readonly string Web = Path.Combine(RepoRoot(), "src", "Web", "FlowOS.Web");

    [Theory]
    [InlineData("Components/Shared/MySeekRequestsBody.razor")]
    [InlineData("Components/Shared/MyPaymentsBody.razor")]
    [InlineData("Components/Pages/Student/MyMembershipsPage.razor")]
    public void TheListPage_SaysItsPanelStandsBesideTheList(string page) =>
        Assert.Contains("CssClass=\"fsh-sheet--beside-list\"", File.ReadAllText(WebSources.Resolve(Path.Combine(Web, page))));

    [Fact]
    public void FromTheWideWidth_TheScrimOfSuchAPanel_TakesNoPointer()
    {
        var css = File.ReadAllText(WebSources.Resolve(Path.Combine(Web, "Components", "Shared", "FlowSheetPanel.razor.css")));
        var wide = css[css.IndexOf("@media (min-width: 1024px)", StringComparison.Ordinal)..css.IndexOf("@media (min-width: 1366px)", StringComparison.Ordinal)];

        Assert.Matches(@"\.fsh-scrim:has\(\+ \.fsh-sheet\.fsh-sheet--beside-list\)\s*\{\s*pointer-events:\s*none;\s*\}", wide);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("tests.repo_root_not_found");
    }
}
