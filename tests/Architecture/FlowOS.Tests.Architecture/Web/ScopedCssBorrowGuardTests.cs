// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Architecture.Web;

// #5176 — A BORROWED SCOPED CLASS INHERITS THE NAME AND NONE OF THE RULES, AND NOTHING SAYS A WORD.
//
// Blazor rewrites a `X.razor.css` selector to `.cls[b-<hash of X>]` and stamps that attribute onto X's
// markup only. So a class defined in `PaymentDetail.razor.css` and written into `DebtDetail.razor` has,
// at runtime, no rules whatsoever — while reading, in both files, exactly like styling that works. The
// build is clean, the bundle really does contain the rule, a grep for the class name finds it, and the
// component renders as raw browser defaults.
//
// That is what shipped: DebtDetail borrowed sixteen `.pd-*` classes from PaymentDetail (and `.pd-note`
// from PractitionerDirectoryPage, an unrelated public page that happens to share the prefix), so its
// payment-method radiogroup rendered as three default grey buttons until an owner saw it on a screen.
// RentChargeDetail had the same defect in its hero and info rows.
//
// The knowledge was not even missing. `CreditDetail.razor.css`'s header comment named the mechanism AND
// both victims — «DebtDetail/RentChargeDetail predate this being written down and still borrow .pd-*
// unstyled; not this task's fix» — and sat there unread, because a note inside a third component's
// stylesheet is not a place anyone looks. component-canon §6b likewise asked for «scoped `.<xx>-shell`
// classes», which reads as a naming convention rather than the correctness rule it is.
//
// So it is a test. A rule that depends on someone remembering it is the rule this repo keeps re-learning.
public sealed class ScopedCssBorrowGuardTests
{
    // EMPTY ON PURPOSE. The defect was wider than the component that surfaced it (#5176 measured 57 borrowed
    // classes in nine components); they were frozen here rather than fixed in the same change, for the
    // reason `WebClientScopeIsolationGuardTests` freezes its own — a guard that cannot be turned on until
    // every violation is gone is a guard that does not get turned on — and drained one component at a
    // time (BookingDetail/MembershipDetail #5390, the rest #5181). A new entry needs a tracking issue.
    //
    // The allowlist CANNOT ROT: a name here whose borrows are all gone fails the second test below, so
    // fixing a component and forgetting to delete its entry is itself a failure. An allowlist that only
    // ever suppresses is how a guard quietly stops guarding.
    private static readonly Dictionary<string, string> KnownBorrowers = new(StringComparer.Ordinal);

    // A class attribute, captured to the end of the line rather than to the next quote — because the
    // next quote is usually not the end of the attribute. Tesseract measured this on the very markup
    // this PR fixes: in `class="dd-opt @(_method == methodId ? "dd-opt--on" : "")"` a capture that stops
    // at the first inner quote yields `dd-opt @(_method == methodId ? ` and never sees `dd-opt--on`.
    // That is the worst blind spot this guard could have: STATE MODIFIERS (`--on`, `--busy`, `--error`)
    // live almost exclusively inside those ternaries, and a borrowed modifier renders unstyled in
    // exactly the state a screenshot is least likely to catch.
    //
    // But the wider capture may NOT simply be tokenized whole, and the first attempt to do so is why
    // this comment is long. Razor expressions inside the attribute carry ordinary C# identifiers, and
    // some of those collide with real class names other components define — `row`, `on`, `off`, `dot`,
    // `k`. Tokenizing the whole region reported seven confident false borrows (`EventDetail` "uses"
    // `.row` because `@(row.IsX ? …)` mentions a loop variable). Over-capturing is only safe when the
    // filter downstream can reject the excess, and the owners map cannot: a short generic identifier is
    // indistinguishable from a short generic class. So only LITERAL class text is read — bare tokens
    // before any `@`, and the contents of quoted strings, which is where a ternary keeps its modifier.
    private static readonly Regex ClassAttribute = new("""class\s*=\s*"([^\r\n>]*)""", RegexOptions.Compiled);
    private static readonly Regex QuotedLiteral = new("\"([^\"]*)\"", RegexOptions.Compiled);
    private static readonly Regex ClassToken = new(@"^[A-Za-z][\w-]*$", RegexOptions.Compiled);

    private static readonly Regex RuleHead = new(@"(?<head>[^{}]+)\{", RegexOptions.Compiled);
    private static readonly Regex Selector = new(@"\.(?<cls>[a-zA-Z_][\w-]*)", RegexOptions.Compiled);

    [Fact]
    public void NoComponentUsesAClassOnlyAnotherComponentsScopedStylesheetDefines()
    {
        var root = FindRepoRoot();
        var webRoot = Path.Combine(root, "src", "Web", "FlowOS.Web");

        // Global stylesheets are fair game — `.flow-panel`, `.flow-inline-message` and friends are shared
        // on purpose and carry no scope attribute. Only `*.razor.css` is rewritten per component.
        var global = new HashSet<string>(StringComparer.Ordinal);
        foreach (var css in WebSources.Enumerate(webRoot, "*.css", SearchOption.AllDirectories).Where(f => !f.EndsWith(".razor.css", StringComparison.Ordinal) && f.Contains(Path.DirectorySeparatorChar + "wwwroot" + Path.DirectorySeparatorChar)))
            AddSelectors(File.ReadAllText(css), global);

        // Owner of each scoped class: the component whose own stylesheet defines it. A class may be
        // defined by several components (each owns its copy); every owner is recorded.
        var owners = ScopedClassOwners(webRoot);
        var byComponent = FindBorrows(webRoot, owners, global);

        var borrowed = byComponent
            .Where(b => !KnownBorrowers.ContainsKey(b.Key))
            .SelectMany(b => b.Value)
            .Distinct()
            .Order()
            .ToList();

        Assert.True(borrowed.Count == 0,
            "A scoped CSS class borrowed from another component renders with NO rules — the name is "
            + "inherited, the styling is not, and nothing in the build says so (#5176). Give the component "
            + "its own .razor.css under its own prefix (component-canon §6b), or move the rule to a global "
            + "stylesheet if it is genuinely shared:"
            + $"{Environment.NewLine}{string.Join(Environment.NewLine, borrowed.Select(b => "  " + b))}");
    }

    // The allowlist above must SHRINK, never merely sit there. A component whose borrows are all fixed
    // and whose entry was left behind would silently re-open the hole for its next borrow.
    [Fact]
    public void EveryAllowlistedBorrower_StillActuallyBorrows()
    {
        var root = FindRepoRoot();
        var webRoot = Path.Combine(root, "src", "Web", "FlowOS.Web");

        var global = new HashSet<string>(StringComparer.Ordinal);
        foreach (var css in WebSources.Enumerate(webRoot, "*.css", SearchOption.AllDirectories).Where(f => !f.EndsWith(".razor.css", StringComparison.Ordinal) && f.Contains(Path.DirectorySeparatorChar + "wwwroot" + Path.DirectorySeparatorChar)))
            AddSelectors(File.ReadAllText(css), global);

        var owners = ScopedClassOwners(webRoot);
        var byComponent = FindBorrows(webRoot, owners, global);

        var stale = KnownBorrowers.Keys.Where(c => !byComponent.ContainsKey(c)).Order().ToList();

        Assert.True(stale.Count == 0,
            "These components no longer borrow anything — delete their KnownBorrowers entries (#5181). "
            + "An allowlist that outlives its violations stops being a record and becomes a blind spot:"
            + $"{Environment.NewLine}{string.Join(Environment.NewLine, stale.Select(s => "  " + s))}");
    }

    private static Dictionary<string, List<string>> FindBorrows(
        string webRoot, Dictionary<string, List<string>> owners, HashSet<string> global)
    {
        var byComponent = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var razor in WebSources.Enumerate(webRoot, "*.razor", SearchOption.AllDirectories))
        {
            if (razor.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                continue;

            var component = Path.GetFileNameWithoutExtension(razor);
            var own = owners.Where(o => o.Value.Contains(component, StringComparer.Ordinal)).Select(o => o.Key);
            var mine = new HashSet<string>(own, StringComparer.Ordinal);

            foreach (Match m in ClassAttribute.Matches(File.ReadAllText(razor)))
            {
                foreach (var raw in LiteralClassNames(m.Groups[1].Value))
                {
                    if (mine.Contains(raw) || global.Contains(raw))
                        continue;

                    // Defined by SOME component's scoped sheet, but not by this one: it will render unstyled.
                    if (owners.TryGetValue(raw, out var definedBy))
                    {
                        if (!byComponent.TryGetValue(component, out var hits))
                            byComponent[component] = hits = [];

                        hits.Add(
                            $"{component}.razor uses .{raw}, defined only in {string.Join(", ", definedBy)}.razor.css");
                    }
                }
            }
        }

        return byComponent;
    }

    // The guard's own control. A test that has never been made to fail is not evidence it can — and this
    // one's whole job is to notice an absence, the failure mode that passes for every wrong reason.
    [Fact]
    public void TheGuardDetectsABorrow_WhenOneIsPlanted()
    {
        var owners = new Dictionary<string, List<string>>(StringComparer.Ordinal) { ["pd-opt"] = ["PaymentDetail"] };
        var global = new HashSet<string>(StringComparer.Ordinal) { "flow-panel" };

        Assert.True(IsBorrowed("pd-opt", "DebtDetail", owners, global));      // the real #5176 shape
        Assert.False(IsBorrowed("pd-opt", "PaymentDetail", owners, global));  // its own class
        Assert.False(IsBorrowed("flow-panel", "DebtDetail", owners, global)); // global, shared on purpose
        Assert.False(IsBorrowed("dd-shell", "DebtDetail", owners, global));   // nobody's scoped class
    }

    [Fact]
    public void TheFirstRuleInsideAMediaBlock_IsADefinition()
    {
        var declared = new HashSet<string>(StringComparer.Ordinal);
        AddSelectors("@media (min-width: 64rem) { .first { margin: 0; } .second ::deep .child { margin: 0; } }", declared);

        Assert.Equal(["first", "second"], declared.Order());
    }

    private static bool IsBorrowed(
        string cls, string component, Dictionary<string, List<string>> owners, HashSet<string> global)
        => !global.Contains(cls)
            && owners.TryGetValue(cls, out var definedBy)
            && !definedBy.Contains(component, StringComparer.Ordinal);

    // Literal class text only: everything before the first Razor expression, plus the contents of every
    // quoted string (a ternary's `"dd-opt--on"`). Never a bare identifier inside an expression.
    private static IEnumerable<string> LiteralClassNames(string attributeValue)
    {
        // The capture runs past the attribute's own closing quote (it stops at the line end or `>`), so
        // the bare run ends at whichever comes first: the closing quote, or the first Razor expression.
        var at = attributeValue.IndexOf('@', StringComparison.Ordinal);
        var quote = attributeValue.IndexOf('"', StringComparison.Ordinal);
        var bareEnd = Math.Min(at < 0 ? attributeValue.Length : at, quote < 0 ? attributeValue.Length : quote);
        var literal = attributeValue[..bareEnd];

        var names = literal.Split((char[])[' ', '\t'], StringSplitOptions.RemoveEmptyEntries).ToList();

        if (at >= 0)
        {
            foreach (Match q in QuotedLiteral.Matches(attributeValue[at..]))
                names.AddRange(q.Groups[1].Value.Split((char[])[' ', '\t'], StringSplitOptions.RemoveEmptyEntries));
        }

        return names.Where(n => ClassToken.IsMatch(n));
    }

    private static Dictionary<string, List<string>> ScopedClassOwners(string webRoot)
    {
        var owners = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var css in WebSources.Enumerate(webRoot, "*.razor.css", SearchOption.AllDirectories))
        {
            if (css.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                continue;

            var component = Path.GetFileName(css)[..^".razor.css".Length];
            var declared = new HashSet<string>(StringComparer.Ordinal);
            AddSelectors(File.ReadAllText(css), declared);

            foreach (var cls in declared)
            {
                if (!owners.TryGetValue(cls, out var list))
                    owners[cls] = list = [];
                list.Add(component);
            }
        }

        return owners;
    }

    // Comments are stripped and only SELECTOR text is scanned, and the planted-borrow run is what forced
    // both. These stylesheets talk about each other in their headers — CreditDetail's says «Mirrors
    // PaymentDetail.razor.css's .pd-shell/.pd-hero rhythm» — so a naive whole-file scan concluded that
    // CreditDetail DEFINES .pd-shell. That is not merely a wrong message: a component whose comment
    // happens to name the class it borrows would have been read as its owner, and its borrow would never
    // have been reported. The guard would have been most blind exactly where the borrow was documented.
    private static void AddSelectors(string css, HashSet<string> into)
    {
        var withoutComments = Regex.Replace(css, @"/\*.*?\*/", " ", RegexOptions.Singleline);

        // The text right before EVERY brace, so the first rule inside an `@media` block is read too and not taken for the at-rule's own text (#13749).
        foreach (Match rule in RuleHead.Matches(withoutComments))
        {
            // `::deep` is Blazor's SANCTIONED way for a parent's stylesheet to reach into a child's
            // markup — the scope attribute lands on the ancestor and descendants match unscoped. So a
            // class behind `::deep` is not a definition this guard may attribute to the writing
            // component: `Profile.razor.css`'s `.pf-nebula ::deep .fa-ambient` legitimately styles
            // FlowAvatar's own element, and counting it as "Profile owns .fa-ambient" reported
            // FlowAvatar as a borrower of a class that is deliberately styled from outside. Only the
            // ancestor half — the part before `::deep`, which is the writer's own markup — is a
            // definition. Found by widening the capture in this same PR: the widened guard's first new
            // finding was this false positive, which is the other half of getting the aim right.
            var selectorText = rule.Groups["head"].Value;
            var deep = selectorText.IndexOf("::deep", StringComparison.Ordinal);
            if (deep >= 0)
                selectorText = selectorText[..deep];

            foreach (Match m in Selector.Matches(selectorText))
                into.Add(m.Groups["cls"].Value);
        }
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
            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
