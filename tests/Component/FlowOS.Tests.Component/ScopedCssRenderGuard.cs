using System.Collections.Frozen;
using System.Reflection;
using System.Text.RegularExpressions;
using AngleSharp.Dom;

namespace FlowOS.Tests.Component;

/// <summary>
/// #3002 — the render half of #2986. Two rules have no guard that can see them, for the same reason:
/// <b>the fact exists only in RENDERED markup.</b>
///
/// Blazor's CSS isolation stamps a scope attribute (<c>b-xxxxx</c>) only on markup authored in that
/// component's own <c>.razor</c>. A scoped rule for a class that lands on someone ELSE's element is dead —
/// it compiles, it looks right, and it styles nothing (#2757, #2821: FlowUpload's own
/// <c>.fu-input</c> rule matched NOTHING because <c>InputFile</c> is a child component, so the raw
/// "Choose File" chrome showed on every platform).
///
/// A static guard for this was attempted and correctly abandoned: measured on the real codebase it
/// produced 116 findings, all legitimate, because class names are composed at runtime —
/// <c>$"fc-card {_elementClass} fc-depth-{Math.Min(Depth, 4)}"</c> (#2992).
///
/// <para><b>The question had to be inverted to become decidable.</b> "Is every scoped class present in the
/// DOM?" is unsatisfiable: 92 of 110 scoped components branch on <c>@if</c>/<c>@foreach</c>, so error,
/// loading and empty states are absent from any given render and would be reported dead on a healthy
/// codebase — a bigger noise pool than the 116, and one no registry of default parameters can fix.
///
/// So this asks the opposite, over what is actually on screen: <b>for every class that IS in the rendered
/// DOM, if some component scopes a rule to it, does this element carry that component's scope
/// attribute?</b> A class absent from the render is skipped, never flagged. That is zero-noise on healthy
/// code by construction, and it is exactly the #2757 shape.</para>
///
/// <para><c>::deep</c> needs no special case: the compiler rewrites <c>::deep .foo</c> to
/// <c>[b-xx] .foo</c>, putting the scope on the ANCESTOR, so <c>.foo</c> never enters the check set at
/// all. Measured: only 2 of 36 <c>::deep</c> pairs surface as a scoped pair.</para>
///
/// <para>Markup written inside a <c>RenderFragment</c> carries the scope of the component that AUTHORED
/// it, not the one that renders it — <c>Profile</c> passes <c>TriggerContent</c> into <c>FlowUpload</c>,
/// and its <c>.pf-av-overlay</c> correctly carries Profile's scope while rendered inside FlowUpload. The
/// rule above handles that without an exception, because it asks about the owning component's scope
/// rather than the rendering one.</para>
/// </summary>
internal static class ScopedCssRenderGuard
{
    /// <summary>One entry per component that has scoped CSS: its scope attribute and the classes it styles.</summary>
    private static readonly Lazy<IReadOnlyList<ScopedComponent>> ByScope = new(Build);

    /// <summary>
    /// CSS comments are stripped BEFORE the selectors are read, and that is not tidiness. The first
    /// version parsed raw text, so a comment in Profile.razor.css explaining that a plain
    /// `.pf-av-edit[b-profile]` would match nothing was itself read as a scoped selector — the guard
    /// reported, fourteen times, the very sentence documenting the bug it exists to catch.
    /// </summary>
    private static readonly Regex Comments = new(@"/\*.*?\*/", RegexOptions.Compiled | RegexOptions.Singleline);

    /// <summary>
    /// A plain scoped selector: <c>.foo[b-xxxxx]</c>. `::deep` compiles to `[b-xx] .foo` — the attribute
    /// precedes the class — so this pattern excludes it without needing to know it exists.
    /// </summary>
    private static readonly Regex ScopedSelector = new(
        @"\.(?<cls>[A-Za-z_][A-Za-z0-9_-]*)\[(?<scope>b-[a-z0-9]+)\]", RegexOptions.Compiled);

    internal sealed record ScopedComponent(string Scope, string Owner, IReadOnlySet<string> Classes);

    internal static void Verify(INode root)
    {
        var elements = Descendants(root).ToList();
        var failures = new List<string>();

        // Judge each component only against ITS OWN classes on ITS OWN elements. Asking instead "does this
        // element carry the scope of whoever styles this class" is wrong twice over: a global class that
        // one component also scopes (`flow-btn-link`) flags every other component that renders it, and an
        // element authored by a component that has no stylesheet carries no scope to match. Neither is a
        // defect. The defect is narrower and this states it exactly: a class this component styles, which
        // IS on screen, and never once on an element this component owns.
        foreach (var (scope, owner, classes) in ByScope.Value)
        {
            var owned = elements.Where(e => e.HasAttribute(scope)).ToList();
            if (owned.Count == 0)
                continue; // this component did not render here — nothing to say about it

            var ownedClasses = owned.SelectMany(e => e.ClassList).ToHashSet(StringComparer.Ordinal);

            foreach (var className in classes)
            {
                if (ownedClasses.Contains(className))
                    continue; // the rule reaches an element this component owns — it works

                // An element owned by ANOTHER component that styles the same class itself is that component's state, not a misdirected
                // rule of this one: the rail and the dock both light their own key with `.is-on` (#10828 7b drew the rail in every shell).
                var strangers = elements
                    .Where(e => e.ClassList.Contains(className))
                    .Where(e => !ByScope.Value.Any(other => other.Scope != scope && other.Classes.Contains(className) && e.HasAttribute(other.Scope)))
                    .ToList();
                if (strangers.Count == 0)
                    continue; // absent from this render (an @if branch, an error state), or another owner's own state — not a claim

                failures.Add(
                    $"`.{className}` is styled by {owner} and IS on screen, but never on an element " +
                    $"{owner} authored — it sits on <{strangers[0].LocalName}>, which belongs to another " +
                    "component. Blazor stamps its scope attribute only on a component's own markup, so " +
                    "that rule matches NOTHING at runtime (#2757/#2821 — FlowUpload's `.fu-input` rule " +
                    "styled nothing, and the raw \"Choose File\" chrome showed on every platform). Reach " +
                    "it with `::deep` from an ancestor this component DOES own; deleting the rule is how " +
                    "that chrome came back.");
            }
        }

        foreach (var element in elements)
            CheckInlineStyle(element, failures);

        if (failures.Count > 0)
            throw new ScopedCssRenderException(failures);
    }

    private static IEnumerable<IElement> Descendants(INode node)
    {
        if (node is IElement self)
            yield return self;

        foreach (var child in node.ChildNodes)
            foreach (var descendant in Descendants(child))
                yield return descendant;
    }

    /// <summary>
    /// Render-time inline styles — RECORDED, not failed, and the distinction is a fact about the app, not
    /// caution. #3002 assumed CSP strips them. It does on the Mini App (`style-src 'self'`), and it does
    /// NOT on the main surface, which sends `style-src 'self' 'unsafe-inline'` deliberately —
    /// SecurityHeadersMiddleware says so in a comment: *required because RadzenDataGrid renders inline
    /// style attributes… remove when RadzenDataGrid is replaced.* Failing on them today would contradict a
    /// decision someone made on purpose and documented.
    ///
    /// So this keeps the ledger instead. What it records is real debt: the styles it finds are invisible to
    /// the author-time #602 hook because they are composed in C# rather than written as a literal
    /// `style=` (PractitionerPublicProfilePage builds its aura with string interpolation), and they work
    /// only while the carve-out stands. <b>Delete the carve-out and this becomes a gate</b> — see
    /// <c>InlineStyleLedgerTests</c>, which fails the moment `'unsafe-inline'` leaves the policy.
    /// </summary>
    internal static IReadOnlyCollection<string> InlineStyles => Recorded;

    /// <summary>The components the guard knows how to judge — non-empty proves it read its inputs.</summary>
    internal static IReadOnlyCollection<string> KnownComponents =>
        ByScope.Value.Select(c => c.Owner).Distinct().ToList();

    private static readonly HashSet<string> Recorded = new(StringComparer.Ordinal);

    private static void CheckInlineStyle(IElement element, List<string> failures)
    {
        var style = element.GetAttribute("style");
        if (!string.IsNullOrWhiteSpace(style))
            lock (Recorded)
                Recorded.Add($"<{element.LocalName} style=\"{style}\">");
    }

    /// <summary>
    /// The scoped rules one stylesheet declares, grouped by scope attribute.
    ///
    /// #3063 — lifted out of <see cref="Build"/> so that comment-stripping is provable rather than
    /// asserted. Stripping comments made this guard quiet, and the same green would follow from it
    /// having stopped reading selectors altogether; from outside, a guard that reports nothing
    /// because the code is clean and one that reports nothing because it went blind look identical.
    /// <c>ScopedCssRenderGuardTests</c> pins both directions on fixture CSS.
    /// </summary>
    internal static IReadOnlyList<ScopedComponent> ParseScopedComponents(string rawCss, string owner) =>
        ScopedSelector.Matches(Comments.Replace(rawCss, string.Empty))
            .GroupBy(m => m.Groups["scope"].Value, m => m.Groups["cls"].Value)
            .Select(g => new ScopedComponent(g.Key, owner, g.ToHashSet(StringComparer.Ordinal)))
            .ToList();

    private static IReadOnlyList<ScopedComponent> Build()
    {
        var scopedCss = FindScopedCssDirectory(FindWebProject());
        var components = new List<ScopedComponent>();

        foreach (var file in Directory.EnumerateFiles(scopedCss, "*.rz.scp.css", SearchOption.AllDirectories))
            components.AddRange(ParseScopedComponents(
                File.ReadAllText(file),
                Path.GetFileName(file).Replace(".rz.scp.css", string.Empty)));

        // Silence is not evidence: a guard that quietly passes when it cannot read its inputs is the
        // defect it exists to catch. Say so instead.
        return components.Count > 0
            ? components
            : throw new InvalidOperationException(
                $"No scoped CSS selectors found under '{scopedCss}'. The guard cannot check anything, which " +
                "is not the same as everything being correct. Build FlowOS.Web first.");
    }

    /// <summary>
    /// Picks the artifact belonging to THIS build, and refuses a stale one.
    ///
    /// The first version took whichever `scopedcss` directory had the newest timestamp. A directory's
    /// mtime does not change when the files inside it are rewritten, so it chose a month-old Release
    /// artifact over the Debug one built minutes earlier — and reported, thirteen times, a rule that had
    /// been fixed hours before. A guard reading the wrong input is not a weaker guard; it is a confident
    /// liar, which is worse than none. So: the configuration is taken from the running assembly, and any
    /// compiled file older than the `.razor.css` it came from is a hard error rather than evidence.
    /// </summary>
    private static string FindScopedCssDirectory(string webProject)
    {
        var configuration = typeof(ScopedCssRenderGuard).Assembly
            .GetCustomAttribute<AssemblyConfigurationAttribute>()?.Configuration ?? "Debug";

        // #11150 — the moniker the suite was BUILT for (`.NETCoreApp,Version=v10.0` → `net10.0`), so a build with another TFM looks in that build's own obj directory.
        var framework = typeof(ScopedCssRenderGuard).Assembly.GetCustomAttribute<System.Runtime.Versioning.TargetFrameworkAttribute>()!.FrameworkName;
        var moniker = "net" + framework[(framework.IndexOf("Version=v", StringComparison.Ordinal) + "Version=v".Length)..];

        var dir = Path.Combine(webProject, "obj", configuration, moniker, "scopedcss");
        if (!Directory.Exists(dir))
            throw new InvalidOperationException(
                $"No scoped-css output at '{dir}'. Build FlowOS.Web in {configuration} before running the " +
                "component suite — the guard cannot check markup against a stylesheet it does not have.");

        foreach (var compiled in Directory.EnumerateFiles(dir, "*.rz.scp.css", SearchOption.AllDirectories))
        {
            var source = Path.Combine(webProject,
                Path.GetRelativePath(dir, compiled).Replace(".rz.scp.css", ".css"));

            if (File.Exists(source) && File.GetLastWriteTimeUtc(source) > File.GetLastWriteTimeUtc(compiled))
                throw new InvalidOperationException(
                    $"'{Path.GetFileName(source)}' is newer than its compiled scoped CSS. The guard would be " +
                    "judging today's markup against yesterday's stylesheet and reporting the difference as a " +
                    "defect. Rebuild FlowOS.Web.");
        }

        return dir;
    }

    private static string FindWebProject()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;

        return dir is null
            ? throw new InvalidOperationException("Could not locate the repository root (no FlowOS.sln above the test assembly).")
            : Path.Combine(dir.FullName, "src", "Web", "FlowOS.Web");
    }
}

internal sealed class ScopedCssRenderException : Exception
{
    internal ScopedCssRenderException(IReadOnlyList<string> failures)
        : base($"Render guard (#3002) found {failures.Count} problem(s) in the rendered markup:{Environment.NewLine}"
            + string.Join(Environment.NewLine + Environment.NewLine, failures))
    {
    }

    // RCS1194 — the standard constructors. Unused here, and required: the analyzer runs as an ERROR under
    // Release, which is how this first reached CI as a red build step.
    internal ScopedCssRenderException()
    {
    }

    internal ScopedCssRenderException(string message) : base(message)
    {
    }

    internal ScopedCssRenderException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
