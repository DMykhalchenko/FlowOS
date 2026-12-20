using FlowOS.Tests.Architecture.Web;
using System.Text;
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture;

// #10631 (D52-K20, owner 2026-11-17 point 3). Measured the day this guard was written: bare <button> in 200+ .razor files, <input> in
// 80, and the Flow* controls (FlowButton, FlowInput, FlowCheckbox, FlowRadio, FlowSwitch, FlowStepper, FlowTextarea, FlowField) in a
// fraction of them — each page hand-rolls the control and its focus ring, size and disabled look, so the controls drift apart.
//
// There are far too many to replace at once, so this is a ratchet, like WallClockReadGuardTests: BareControlBaseline.txt records how
// many bare buttons, inputs and textareas each .razor file has now. A file may not gain one, a new file may not start with one, and a file
// that lost some must say so in the baseline, so a cleanup in one place cannot be spent on a new bare control in another. The Flow*
// components themselves are the controls and are not counted; <input type="hidden"> is not a control a person sees and is not counted.
// To lower the baseline after a replacement, or to see the fresh numbers:
//   FLOWOS_UPDATE_BARE_CONTROL_BASELINE=1 dotnet test tests/Architecture/FlowOS.Tests.Architecture --filter BareControl
// The update refuses to RAISE a count: that is a decision to make in review, by editing the file by hand.
public sealed class BareControlGuardTests
{
    private const string BaselineFile = "BareControlBaseline.txt";
    private const string UpdateVariable = "FLOWOS_UPDATE_BARE_CONTROL_BASELINE";

    private static readonly string RepoRoot = FindRepoRoot();

    // A tag's attributes may hold `=>` (an @onclick lambda), so the tag ends at the first `>` that is not the tail of `=>`.
    private const string Attributes = @"(?:=>|[^>])*";

    private static readonly Regex Button = new(@"<button\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex Input = new(@"<input\b(?<attributes>" + Attributes + ")", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex Textarea = new(@"<textarea\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex HiddenType = new(@"\btype\s*=\s*""hidden""", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex RazorComment = new(@"@\*.*?\*@", RegexOptions.Compiled | RegexOptions.Singleline);
    private static readonly Regex HtmlComment = new(@"<!--.*?-->", RegexOptions.Compiled | RegexOptions.Singleline);
    private static readonly Regex FlowComponent = new(@"^Flow[A-Z].*\.razor$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly record struct Counts(int Buttons, int Inputs, int Textareas)
    {
        public int Total => Buttons + Inputs + Textareas;

        public bool Exceeds(Counts other) => Buttons > other.Buttons || Inputs > other.Inputs || Textareas > other.Textareas;

        public bool BelowOrEqual(Counts other) => !Exceeds(other);
    }

    [Fact]
    public void NoFileGainsABareControl()
    {
        var baseline = ReadBaseline();
        var current = Measure(RepoRoot);

        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            var raised = current.Where(kv => kv.Value.Exceeds(baseline.GetValueOrDefault(kv.Key))).Select(kv => kv.Key).ToList();
            Assert.True(
                baseline.Count == 0 || raised.Count == 0,
                $"[CTRL-001] {UpdateVariable}=1 only lowers the baseline. These files gained a bare control — use the Flow* component or, if the "
                + "control is deliberate, edit the baseline by hand so the review sees it:\n  " + string.Join("\n  ", raised));
            File.WriteAllText(BaselinePath(), Render(current), new UTF8Encoding(false));
            return;
        }

        var gained = current
            .Where(kv => kv.Value.Exceeds(baseline.GetValueOrDefault(kv.Key)))
            .Select(kv => $"{kv.Key}: {Describe(baseline.GetValueOrDefault(kv.Key))} -> {Describe(kv.Value)}")
            .ToList();

        Assert.True(
            gained.Count == 0,
            "[CTRL-001] These files have more bare <button>/<input>/<textarea> than the baseline allows (D52-K20):\n  "
            + string.Join("\n  ", gained)
            + "\nRemediation: FlowButton, FlowInput, FlowCheckbox, FlowRadio, FlowSwitch, FlowStepper, FlowTextarea or FlowField (docs/ui/components).");
    }

    [Fact]
    public void TheBaselineIsLoweredWhenAFileLosesBareControls()
    {
        // The update run rewrites the baseline in the sibling test; reporting the old one as stale in the same run would make the documented command exit red.
        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1") return;

        var baseline = ReadBaseline();
        var current = Measure(RepoRoot);

        var stale = baseline
            .Where(kv => !kv.Value.BelowOrEqual(current.GetValueOrDefault(kv.Key)))
            .Select(kv => $"{kv.Key}: baseline {Describe(kv.Value)}, now {Describe(current.GetValueOrDefault(kv.Key))}")
            .ToList();

        Assert.True(
            stale.Count == 0,
            "[CTRL-002] The baseline is higher than the code — a file lost bare controls. Lower it so the room is not spent on a new one elsewhere: "
            + $"{UpdateVariable}=1 dotnet test tests/Architecture/FlowOS.Tests.Architecture --filter BareControl\n  "
            + string.Join("\n  ", stale));
    }

    // A guard that can only pass has not been shown to answer "no".
    [Theory]
    [InlineData("<button type=\"button\" class=\"x\">Go</button>", 1, 0, 0)]
    [InlineData("<button @onclick=\"() => Go()\">A</button><button>B</button>", 2, 0, 0)]
    [InlineData("<input type=\"text\" @oninput=\"e => V = e.Value?.ToString()\" />", 0, 1, 0)]
    [InlineData("<input type=\"hidden\" name=\"t\" value=\"@T\" />", 0, 0, 0)]
    [InlineData("<input @onchange=\"() => Go()\" type=\"hidden\" />", 0, 0, 0)]
    [InlineData("<textarea rows=\"3\"></textarea>", 0, 0, 1)]
    [InlineData("<FlowButton Label=\"x\" /><FlowInput @bind-Value=\"V\" />", 0, 0, 0)]
    [InlineData("@* <button>old</button> *@<!-- <input /> -->", 0, 0, 0)]
    [InlineData("<buttons>", 0, 0, 0)]
    public void TheDetectorCountsABareControlAndNothingElse(string source, int buttons, int inputs, int textareas) =>
        Assert.Equal(new Counts(buttons, inputs, textareas), Count(source));

    [Fact]
    public void ThePlantedOffenderIsReportedAsGained_AndAFlowComponentIsNotCounted()
    {
        var root = Path.Combine(Path.GetTempPath(), "barecontrol-" + Guid.NewGuid().ToString("N"));
        var dir = Path.Combine(root, "src", "Web", "FlowOS.Web", "Components");
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "Planted.razor"), "<button>x</button><input type=\"text\" />");
            File.WriteAllText(Path.Combine(dir, "FlowPlanted.razor"), "<button>the control itself</button>");

            var measured = Measure(root);

            Assert.Equal(new Counts(1, 1, 0), measured["src/Web/FlowOS.Web/Components/Planted.razor"]);
            Assert.DoesNotContain(measured.Keys, k => k.EndsWith("FlowPlanted.razor", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string Describe(Counts c) => $"{c.Buttons} buttons, {c.Inputs} inputs, {c.Textareas} textareas";

    private static Counts Count(string source)
    {
        source = HtmlComment.Replace(RazorComment.Replace(source, string.Empty), string.Empty);
        var inputs = Input.Matches(source).Count(m => !HiddenType.IsMatch(m.Groups["attributes"].Value));
        return new Counts(Button.Matches(source).Count, inputs, Textarea.Matches(source).Count);
    }

    private static SortedDictionary<string, Counts> Measure(string root)
    {
        var result = new SortedDictionary<string, Counts>(StringComparer.Ordinal);
        var src = Path.Combine(root, "src");
        if (!Directory.Exists(src)) return result;

        foreach (var file in WebSources.Enumerate(src, "*.razor", SearchOption.AllDirectories))
        {
            var relative = WebSources.Relative(root, file).Replace('\\', '/');
            if (relative.Contains("/bin/", StringComparison.Ordinal) || relative.Contains("/obj/", StringComparison.Ordinal)) continue;
            if (FlowComponent.IsMatch(Path.GetFileName(file))) continue;

            var counts = Count(File.ReadAllText(file));
            if (counts.Total > 0) result[relative] = counts;
        }

        return result;
    }

    private static Dictionary<string, Counts> ReadBaseline() =>
        File.ReadAllLines(BaselinePath())
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .Select(l => l.Split('\t'))
            .ToDictionary(p => p[0], p => new Counts(int.Parse(p[1]), int.Parse(p[2]), int.Parse(p[3])), StringComparer.Ordinal);

    private static string Render(SortedDictionary<string, Counts> current)
    {
        var sb = new StringBuilder();
        sb.Append("# Bare <button>, <input> (not hidden) and <textarea> per .razor file outside the Flow* components — a ratchet, see BareControlGuardTests (#10631, D52-K20).\n");
        sb.Append("# path<TAB>buttons<TAB>inputs<TAB>textareas. Only ever lowered; regenerate with ").Append(UpdateVariable).Append("=1.\n");
        foreach (var (path, c) in current)
            sb.Append(path).Append('\t').Append(c.Buttons).Append('\t').Append(c.Inputs).Append('\t').Append(c.Textareas).Append('\n');
        return sb.ToString();
    }

    private static string BaselinePath() => Path.Combine(RepoRoot, "tests", "Architecture", "FlowOS.Tests.Architecture", BaselineFile);

    private static string FindRepoRoot()
    {
        var current = AppContext.BaseDirectory;
        while (current is not null && !File.Exists(Path.Combine(current, "FlowOS.sln")))
            current = Path.GetDirectoryName(current);

        return current ?? throw new InvalidOperationException("FlowOS.sln not found above the test binaries.");
    }
}
