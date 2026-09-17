using System.Text;
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Rule-scoped guard for #3389 (epic #3386): a native form control that FlowOS also styles must
/// strip the OS chrome, or be named here as deliberately native.
///
/// This class of defect has been filed SIX times — #937, #1981, #2767, #2835, #3301, #3374 — and
/// each filing fixed one control and guarded one selector. FlowSelectCssGuardTests asserted
/// `appearance: none` inside the rule block for `.flow-select`; it was a monument to #898 and was
/// structurally incapable of noticing `.dtf-time-sel`, a control INTRODUCED BY the fix for #3301.
/// A fix produced the next instance of the defect it closed while the guard watched a different
/// door.
///
/// So this guard does not name selectors. It DISCOVERS every native control in the Razor tree,
/// resolves the CSS that can govern it (its component's own scoped sheet plus the global app.css) and
/// fails when nothing addresses the control's appearance. A control added tomorrow is covered on the
/// day it is added rather than on the day it is reported.
///
/// That candidate set is a deliberate simplification, not a claim about CSS: a parent's scoped sheet
/// CAN reach a child through `::deep`, and FlowUpload's own sheet does exactly that (`.fu ::deep
/// .fu-input`) to hide its internal `InputFile` — every caller (Profile, VenuesPage, CreateSlotPage)
/// inherits the hide for free rather than each declaring its own `::deep` rule (#4766 removed
/// CreateSlotPage's, which predated its migration onto FlowUpload). `InputFile` (`type=file`) is
/// excluded by canon anyway, so the gap is dormant today — but a native control whose only chrome
/// strip arrives via a parent's `::deep` would be reported as a violation it cannot fix. Caught in
/// review by Zenbook on PR #3422, recorded rather than papered over.
///
/// Shape copied from WebClientScopeIsolationGuardTests (#2454): an explicit allowlist that shrinks,
/// each entry carrying its reason, so the remaining debt is a ledger anyone can read instead of a
/// silence.
/// </summary>
public sealed class NativeControlChromeGuardTests
{
    /// <summary>
    /// Input types browsers render with their own OS chrome. Checkbox and radio are absent BY CANON,
    /// not by oversight — component-canon §2 says "Checkbox / radio | Native, `accent-color: --take`.
    /// No custom box chrome." Flagging them would make the guard demand a canon violation.
    /// `file` is absent because the canonical pattern is a visually-hidden input behind a styled
    /// label, which strips nothing and is correct; a guard that over-blocks gets switched off.
    /// </summary>
    private static readonly string[] ChromedInputTypes =
        ["time", "date", "datetime-local", "month", "week", "number", "range", "search"];

    /// <summary>
    /// Controls where the OS chrome IS the design. Remove an entry only when the control stops being
    /// deliberately native; do not add one to silence a finding you have not thought about.
    /// </summary>
    private static readonly Dictionary<string, string> DeliberatelyNative = new(StringComparer.Ordinal)
    {
        ["FlowDateTimeField.razor → input[type=\"datetime-local\"].flow-input.dtf-native"] =
            "Touch canon: the native picker is the design on phones (frontend-ux Step 3 — «native date/time "
            + "pickers on touch»), and app.css `.flow-input[type=\"datetime-local\"]` deliberately reserves "
            + "padding-right for the browser's own picker button. Hidden entirely at ≥768px, where the washi "
            + "`.dtf-trigger` + popup take over. #3943 removed the type=\"time\" sibling entry: TimeOnlyMode "
            + "no longer renders a native input at all, on either form factor — see FlowTimeField.",
        ["FlowDateTimeField.razor → input[type=\"date\"].flow-input.dtf-native"] =
            "#5844 — DateOnlyMode's sibling of the datetime-local entry above, same reasoning: the native "
            + "date picker is the touch design, hidden at ≥768px behind the same washi `.dtf-trigger` + "
            + "popup (with its time footer suppressed for this mode). Split into a literal-`type` `@if`/"
            + "`else` rather than one `type=\"@(cond ? … : …)\"` input specifically so this guard's "
            + "literal-scan discovery keeps seeing both controls — see the component's own comment.",
        // `.fu-zoom-range` was allowlisted here by #3389 and is now FIXED (#3418), so the entry is gone.
        // Its stated reason was wrong and worth recording once: it claimed the crop overlay "cannot be
        // reached by this host's screenshot harness", citing #2933. The harness has two scripts dedicated
        // to that overlay — `cropshot.js` and `crop-claims.js`, both of which already name
        // `fu-zoom-range` — and #2933 is the issue that DOCUMENTED how to reach it (the
        // `DOM.setFileInputFiles` container-path rule in `_cdp.js`). An instruction was cited as a
        // blocker. A false "cannot be verified" note inside an allowlist is self-perpetuating: the next
        // reader believes it and leaves the entry alone. If an entry here ever says something cannot be
        // checked, check it before trusting it.
    };

    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly string WebRoot = Path.Combine(RepoRoot, "src", "Web", "FlowOS.Web");

    private static readonly string GlobalCssPath =
        Path.Combine(WebRoot, "wwwroot", "css", "app.css");

    [Fact]
    public void EveryNativeControl_StripsItsOsChrome_OrIsNamedAsDeliberatelyNative()
    {
        var unstripped = FindUnstripped(WebRoot, GlobalCssPath)
            .Where(key => !DeliberatelyNative.ContainsKey(key))
            .ToArray();

        Assert.True(
            unstripped.Length == 0,
            "These native form controls draw the browser's own chrome on top of FlowOS styling — the class "
            + "of defect filed as #937, #1981, #2767, #2835, #3301, #3374. Add `appearance: none` (plus "
            + "`-webkit-appearance: none`) to the rule that governs each, or name it in DeliberatelyNative "
            + $"with the reason its OS chrome is the design: {string.Join("; ", unstripped)}");
    }

    [Fact]
    public void DeliberatelyNativeAllowlist_HasNoStaleEntries()
    {
        var discovered = Discover(WebRoot).Select(Key).ToHashSet(StringComparer.Ordinal);
        var stale = DeliberatelyNative.Keys.Where(key => !discovered.Contains(key)).ToArray();

        Assert.True(
            stale.Length == 0,
            "These allowlist entries no longer match any control in the Razor tree (removed, renamed, or its "
            + $"classes changed — drop them): {string.Join(", ", stale)}");
    }

    /// <summary>
    /// The control case. An absence assertion with nothing that makes it fail proves only that the
    /// detector is quiet, which is also what a broken detector looks like — the mistake this repo has
    /// made before. So the same detection runs twice over a synthetic tree that differs in exactly one
    /// declaration, and the guard must see the difference.
    /// </summary>
    [Fact]
    public void Detector_ReportsAControl_WhenItsChromeStripIsRemoved()
    {
        var dir = Directory.CreateTempSubdirectory("flowos-chrome-guard");
        try
        {
            var razor = Path.Combine(dir.FullName, "Probe.razor");
            var scoped = Path.Combine(dir.FullName, "Probe.razor.css");
            var globalCss = Path.Combine(dir.FullName, "app.css");
            File.WriteAllText(razor, "<select class=\"probe-select\" @onchange=\"OnChanged\"></select>");
            File.WriteAllText(globalCss, string.Empty);

            File.WriteAllText(scoped, ".probe-select { border: none; appearance: none; }");
            Assert.Empty(FindUnstripped(dir.FullName, globalCss));

            File.WriteAllText(scoped, ".probe-select { border: none; }");
            Assert.Equal(["Probe.razor → select.probe-select"], FindUnstripped(dir.FullName, globalCss));
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    private static string[] FindUnstripped(string razorRoot, string globalCssPath)
    {
        var globalCss = File.Exists(globalCssPath) ? ParseRules(File.ReadAllText(globalCssPath)) : [];

        return Discover(razorRoot)
            .Where(control => !HasChromeStrip(control, globalCss))
            .Select(Key)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    private static bool HasChromeStrip(NativeControl control, IReadOnlyList<CssRule> globalCss)
    {
        var scopedPath = control.RazorPath + ".css";
        var scoped = File.Exists(scopedPath) ? ParseRules(File.ReadAllText(scopedPath)) : [];

        return scoped.Concat(globalCss).Any(rule => Targets(rule, control) && StripsAppearance(rule));
    }

    private static bool StripsAppearance(CssRule rule) =>
        // `textfield` is a strip too: app.css uses it to remove the number spinners.
        Regex.IsMatch(rule.Declarations, @"(^|[\s;{])(-webkit-|-moz-)?appearance\s*:\s*(none|textfield)");

    /// <summary>
    /// A rule governs the control when the RIGHTMOST compound of one of its selectors lands on it —
    /// anchoring on the right is what lets `.cf-field select` cover a select carrying no class of its
    /// own, while `.cf-field input` does not.
    ///
    /// KNOWN LIMIT — a functional pseudo-class holding the element is opaque to this. `.cf-field
    /// :is(select, input[type=date])` has a rightmost compound of `:is(…)`, which starts with neither a
    /// class the control carries nor its element name, so the rule is not credited: if the ONLY chrome
    /// strip for a control lives in an `:is()`/`:where()` list, the guard reports a violation that the
    /// author has in fact already fixed. Bracketed `::deep(…)` behaves the same way. No such selector
    /// exists over a select or input in this repo today (verified), so this is a sleeping gap rather than
    /// an active false positive — but the next person to write one should find this note instead of a
    /// confusing failure. Fixing it means matching inside the pseudo-class argument list, which is worth
    /// doing when the first real case appears, not on speculation. Raised by Zenbook reviewing #3422.
    /// </summary>
    private static bool Targets(CssRule rule, NativeControl control)
    {
        foreach (var selector in rule.Selectors)
        {
            var compound = RightmostCompound(selector);
            if (compound.Length == 0)
                continue;

            if (control.Classes.Any(c => Regex.IsMatch(compound, @"\." + Regex.Escape(c) + @"(?![\w-])")))
                return true;

            if (control.Id.Length > 0 && compound.Contains('#' + control.Id, StringComparison.Ordinal))
                return true;

            if (!compound.StartsWith(control.Element, StringComparison.Ordinal))
                continue;

            // `input[type="time"]` only governs a time input; a bare `input` governs any of them.
            var typeFilter = Regex.Match(compound, @"\[\s*type\s*=\s*[""']?(?<t>[\w-]+)");
            if (!typeFilter.Success || typeFilter.Groups["t"].Value == control.Type)
                return true;
        }

        return false;
    }

    private static string RightmostCompound(string selector)
    {
        var trimmed = selector.Trim();
        var depth = 0;

        for (var i = trimmed.Length - 1; i >= 0; i--)
        {
            var ch = trimmed[i];
            if (ch is ']' or ')')
                depth++;
            else if (ch is '[' or '(')
                depth--;
            else if (depth == 0 && (char.IsWhiteSpace(ch) || ch is '>' or '+' or '~'))
                return trimmed[(i + 1)..];
        }

        return trimmed;
    }

    private static IEnumerable<NativeControl> Discover(string razorRoot)
    {
        foreach (var path in Directory.EnumerateFiles(razorRoot, "*.razor", SearchOption.AllDirectories))
        {
            var markup = StripComments(File.ReadAllText(path));

            foreach (var (element, attributes) in OpenTags(markup))
            {
                var type = AttributeValue(attributes, "type");

                if (element == "input" && !ChromedInputTypes.Contains(type))
                    continue;

                yield return new NativeControl(
                    path,
                    element,
                    type,
                    StaticClasses(AttributeValue(attributes, "class")),
                    AttributeValue(attributes, "id"));
            }
        }
    }

    /// <summary>
    /// Razor and HTML comments are prose, not markup. Several of this repo's comments quote the very
    /// markup they warn against — «NOT a native &lt;input type="time"&gt;», «never a native
    /// &lt;select&gt;» — so a scanner that reads them reports the warning as the violation.
    /// </summary>
    private static string StripComments(string markup) =>
        Regex.Replace(
            Regex.Replace(markup, @"@\*.*?\*@", string.Empty, RegexOptions.Singleline),
            @"<!--.*?-->", string.Empty, RegexOptions.Singleline);

    /// <summary>
    /// Scans for `select`/`input` open tags. Written as a scanner rather than a regex because Razor
    /// attribute values legitimately contain both `>` and nested quotes inside `@( … )` expressions,
    /// and a `[^>]*` match cuts the tag short on the first of them.
    /// </summary>
    private static IEnumerable<(string Element, string Attributes)> OpenTags(string markup)
    {
        foreach (Match open in Regex.Matches(markup, @"<(?<el>select|input)(?=[\s/>])"))
        {
            var i = open.Index + open.Length;
            var attributes = new StringBuilder();
            var quote = '\0';
            var razorDepth = 0;

            while (i < markup.Length)
            {
                var ch = markup[i];

                if (razorDepth > 0)
                {
                    if (ch == '(') razorDepth++;
                    else if (ch == ')') razorDepth--;
                }
                else if (quote != '\0')
                {
                    if (ch == '@' && i + 1 < markup.Length && markup[i + 1] == '(') razorDepth = 1;
                    else if (ch == quote) quote = '\0';
                }
                else if (ch is '"' or '\'')
                {
                    quote = ch;
                }
                else if (ch == '>')
                {
                    break;
                }

                attributes.Append(ch);
                i++;
            }

            yield return (open.Groups["el"].Value, attributes.ToString());
        }
    }

    private static string AttributeValue(string attributes, string name)
    {
        var match = Regex.Match(attributes, @"(^|\s)" + name + @"\s*=\s*""(?<v>[^""]*)""");
        return match.Success ? match.Groups["v"].Value : string.Empty;
    }

    /// <summary>
    /// Only the literal class tokens — an `@(...)`-interpolated one names a state class the guard
    /// cannot resolve statically, and guessing at it would produce findings nobody can act on.
    /// </summary>
    private static string[] StaticClasses(string classAttribute) =>
        classAttribute
            .Split((char[])[' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Where(token => !token.Contains('@') && Regex.IsMatch(token, @"^[\w-]+$"))
            .ToArray();

    private static string Key(NativeControl control)
    {
        var element = control.Element == "input" ? $"input[type=\"{control.Type}\"]" : control.Element;
        var classes = string.Concat(control.Classes.Select(c => '.' + c));
        var id = control.Id.Length > 0 && classes.Length == 0 ? '#' + control.Id : string.Empty;

        return $"{Path.GetFileName(control.RazorPath)} → {element}{classes}{id}";
    }

    private static List<CssRule> ParseRules(string css)
    {
        // Comments can hold braces, and an at-rule header is not a selector — drop both so the
        // rules nested inside a @media block are matched on their own terms.
        var stripped = Regex.Replace(css, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
        stripped = Regex.Replace(stripped, @"@[\w-]+[^{;]*\{", string.Empty);

        return Regex.Matches(stripped, @"(?<sel>[^{}]+)\{(?<decl>[^{}]*)\}")
            .Select(m => new CssRule(
                m.Groups["sel"].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries),
                m.Groups["decl"].Value))
            .ToList();
    }

    private sealed record NativeControl(
        string RazorPath,
        string Element,
        string Type,
        string[] Classes,
        string Id);

    private sealed record CssRule(string[] Selectors, string Declarations);

    private static string FindRepoRoot()
    {
        // Honour REPO_ROOT first: under the CI container's --artifacts-path the test binaries live
        // outside the source tree, so walking up from BaseDirectory can't find FlowOS.sln (#918).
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
