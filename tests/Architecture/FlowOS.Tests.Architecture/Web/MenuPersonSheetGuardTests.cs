// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #10108 («Меню», the person alone — <c>/me/account</c> → <c>/me/feed?menu=me</c>; boards MeStudent, MeStudentDark, MeOwner, MeOwnerPhoto): on a phone the sheet is 35 px over the card and 44 under it (499 high at 844,
/// the card at y = 380), whatever the dock of four keys does at the bottom. That is a 40 px handle with 11 above it and 12 under it, and 20 px under the card. A sheet that gives the handle or the card's wrapper its
/// old room puts the card back at y = 400 and the sheet 35 px short.
/// </summary>
public sealed class MenuPersonSheetGuardTests
{
    private static readonly string Css = File.ReadAllText(Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "LauncherSheet.razor.css"));

    private const string Phone = @"@media \(max-width: 767\.98px\)\s*\{";

    [Fact]
    public void OnAPhone_ThePersonSheetsHandleIsFortyWideWithElevenAbove_AndTwelveUnder()
    {
        Assert.Matches(Phone + @"\s*\.ls-sheet\.ls-sheet--me \.ls-grab\s*\{\s*width:\s*40px;\s*margin:\s*11px auto 12px;", Css);
    }

    [Fact]
    public void OnAPhone_TwentyPxStandUnderThePersonsCard_AndNoneOverIt()
    {
        Assert.Matches(Phone + @"[^@]*\.ls-sheet--me \.dp-me\s*\{\s*padding:\s*0 0 20px;", Css);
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

            current = Directory.GetParent(current)?.FullName;
        }

        throw new InvalidOperationException("Could not locate the repository root (FlowOS.sln).");
    }
}
