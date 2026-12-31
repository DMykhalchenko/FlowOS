using System.Globalization;
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// #10734 (audit D52-N15, class К4): a text field below 16 px makes iOS Safari zoom the page when it takes focus (component-canon §1: body and input ≥ 16 px on mobile). The fields the audit measured at 14–15 px
// are listed here, each with the stylesheet that sets its size, and each must declare `1rem` or at least 16px. The list is the audit's, not a census — a field joins it when it is found short.
public sealed partial class FieldFontFloorGuardTests
{
    private const string Pages = "src/Web/FlowOS.Web/Components/Pages/";

    public static TheoryData<string, string> AuditedFields() => new()
    {
        { "src/Web/FlowOS.Web.UI/Components/Pages/Notifications/InboxMessagesTab.razor.css", ".ib-search-field" },
        { "src/Web/FlowOS.Web.UI/Components/Pages/Notifications/NewChatPicker.razor.css", ".nc-field" },
        { "src/Web/FlowOS.Web.UI/Components/Shared/MeFeedbackBody.razor.css", ".mf-field textarea" },
        { Pages + "Practitioner/VenuesPage.razor.css", ".ven-input" },
        { Pages + "Platform/Feedback/FeedbackQueuePage.razor.css", ".fb-reply-text" },
        { Pages + "Platform/Legal/LegalDocumentEditorPage.razor.css", ".le-reason-in" },
        { Pages + "Platform/Roles/PlatformRolesPage.razor.css", ".rl-sheet-reason" },
    };

    [Theory]
    [MemberData(nameof(AuditedFields))]
    public void TheFieldIsAtLeast16Px(string relativePath, string selector)
    {
        var css = File.ReadAllText(Path.Combine(FindRepoRoot(), relativePath));
        var sizes = FontSizesOf(css, selector);

        Assert.True(sizes.Count > 0, $"{relativePath}: no rule for `{selector}` declares a font size — the guard cannot see it, so it proves nothing.");
        Assert.True(
            sizes.All(px => px >= 16),
            $"{relativePath}: `{selector}` declares {string.Join(", ", sizes.Select(s => $"{s}px"))}; a field under 16 px zooms the page on focus in iOS Safari (component-canon §1; audit D52-N15 class К4). Use `1rem`.");
    }

    [Fact]
    public void TheGuardSeesAShortField_SoItsSilenceMeansSomething()
    {
        Assert.Equal([14d], FontSizesOf(".a-in { font: 400 14px var(--sans); }", ".a-in"));
        Assert.Equal([15d], FontSizesOf(".a-in {\n    font-size: 15px;\n}", ".a-in"));
        Assert.Equal([16d], FontSizesOf(".a-in { font: 400 1rem/1.4 var(--sans); }", ".a-in"));
        Assert.Equal([16d], FontSizesOf(".a-in, .a-b { font: inherit; font-size: 1rem; }", ".a-in"));
        Assert.Empty(FontSizesOf(".a-in { font: inherit; }", ".a-in"));
    }

    private static List<double> FontSizesOf(string css, string selector)
    {
        var sizes = new List<double>();
        foreach (Match rule in Rules().Matches(Comments().Replace(css, string.Empty)))
        {
            if (!rule.Groups["sel"].Value.Split(',', StringSplitOptions.TrimEntries).Contains(selector))
                continue;

            foreach (Match size in Size().Matches(rule.Groups["body"].Value))
            {
                var value = double.Parse(size.Groups["n"].Value, CultureInfo.InvariantCulture);
                sizes.Add(size.Groups["unit"].Value == "rem" ? value * 16 : value);
            }
        }

        return sizes;
    }

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex Comments();

    [GeneratedRegex(@"(?<sel>[^{}]+)\{(?<body>[^{}]*)\}")]
    private static partial Regex Rules();

    // `font-size: 15px` and the size slot of the `font:` shorthand (`font: 400 15px/1.4 var(--sans)`).
    [GeneratedRegex(@"(?<![\w-])font-size\s*:\s*(?<n>\d+(\.\d+)?)(?<unit>px|rem)|(?<![\w-])font\s*:[^;}]*?\s(?<n>\d+(\.\d+)?)(?<unit>px|rem)")]
    private static partial Regex Size();

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test binaries.");
    }
}
