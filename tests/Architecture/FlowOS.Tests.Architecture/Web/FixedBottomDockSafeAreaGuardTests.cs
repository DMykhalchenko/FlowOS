using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// #10736 (audit D52-N15, class К7): a sticky CTA fixed to the bottom pads `env(safe-area-inset-bottom)` (frontend-ux Step 4), or on an iPhone with a home indicator it sits on the indicator.
// The three docks the audit found are listed with the file that styles them; the list is the audit's, not a census — a new fixed bottom dock joins it when it is found without the inset.
public sealed partial class FixedBottomDockSafeAreaGuardTests
{
    private const string Pages = "src/Web/FlowOS.Web/Components/Pages/";

    public static TheoryData<string, string> AuditedDocks() => new()
    {
        { Pages + "Public/FeedbackPage.razor.css", ".fb-dock" },
        { Pages + "Public/ConversionFormPage.razor.css", ".cf-dock" },
        { Pages + "Public/ConversionFormPage.razor.css", ".rq-dock" },
    };

    [Theory]
    [MemberData(nameof(AuditedDocks))]
    public void TheFixedDockPadsTheSafeAreaInset(string relativePath, string selector)
    {
        var css = File.ReadAllText(Path.Combine(FindRepoRoot(), relativePath));

        Assert.True(
            PadsTheInset(css, selector),
            $"{relativePath}: the `bottom` offset of `{selector}` does not use `env(safe-area-inset-bottom)` (frontend-ux Step 4; audit D52-N15 class К7).");
    }

    [Fact]
    public void TheGuardSeesAPlainPixelOffset_SoItsSilenceMeansSomething()
    {
        Assert.False(PadsTheInset(".a-dock { position: fixed; bottom: 22px; }", ".a-dock"));
        Assert.False(PadsTheInset(".a-dock { position: fixed; padding-bottom: env(safe-area-inset-bottom); bottom: 22px; }", ".a-dock"));
        Assert.False(PadsTheInset(".b-dock { bottom: max(calc(env(safe-area-inset-bottom) - 5px), 22px); }", ".a-dock"));
        Assert.True(PadsTheInset(".a-dock { position: fixed; bottom: max(calc(env(safe-area-inset-bottom) - 5px), 22px); }", ".a-dock"));
    }

    private static bool PadsTheInset(string css, string selector)
    {
        foreach (Match rule in Rules().Matches(Comments().Replace(css, string.Empty)))
        {
            if (rule.Groups["sel"].Value.Split(',', StringSplitOptions.TrimEntries).Contains(selector) && Bottom().IsMatch(rule.Groups["body"].Value))
                return true;
        }

        return false;
    }

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex Comments();

    [GeneratedRegex(@"(?<sel>[^{}]+)\{(?<body>[^{}]*)\}")]
    private static partial Regex Rules();

    [GeneratedRegex(@"(?<![\w-])bottom\s*:[^;}]*env\(safe-area-inset-bottom\)")]
    private static partial Regex Bottom();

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
