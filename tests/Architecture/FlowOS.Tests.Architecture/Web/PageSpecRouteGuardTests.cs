using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Keeps the page-spec tree (<c>docs/ui/pages/&lt;route&gt;/spec.md</c>) honest against
/// the real routable surface. Every route a page spec declares in its metadata must
/// point at something that actually exists. This catches specs written for renamed,
/// deleted, or never-built routes — the drift where docs drift from implementation.
/// (The reverse direction — every route has a spec — is an aspirational coverage goal
/// filled in as each page gets its washi pass, not yet enforced.)
///
/// "Exists" has TWO forms, because not every user-facing page in this product is a
/// Blazor route (#3052):
///   • an <c>@page</c> directive in the Web component tree, or
///   • a static bundle directory under <c>wwwroot</c> — the Telegram Mini App is served
///     from <c>wwwroot/telegram-miniapp/</c> and has no <c>@page</c> anywhere, because it
///     renders inside Telegram's webview rather than the FlowOS shell.
///
/// The second form is deliberately NOT a keyword escape hatch: the declared path must
/// resolve to a real directory on disk. A spec pointing at a static bundle nobody built
/// still fails, which is the property this guard exists to protect. Widening it to "any
/// spec may opt out" would have made the guard advisory, and an advisory guard is the
/// thing it was written to prevent.
///
/// <para><b>#3063 — A DECLARATION IS A POSITION, NOT A PATTERN.</b> This guard used to pull
/// every backticked path off the <c>**Route**</c> line, so metadata and prose were read
/// alike. They share that line: <c>admin/schedule</c>'s cell names the create/edit forms
/// after the route, and <c>account/settings</c> declares <c>none</c> and then mentions a
/// deep-link fallback. Ten of the 78 route lines carry such a mention. It passed only
/// because those paths happened to exist — the waiting failure was a spec writing
/// "replaces <c>/old/route</c>", which fails on a route nobody declared and that was named
/// precisely because it was REMOVED. The natural fix for that report is to stop writing
/// the sentence, which is a guard editing the documentation.
///
/// So the declaration is now taken from the METADATA POSITION — the head of the route
/// cell — and everything after it is prose. The same rule reads the same way for the
/// other two guards of this shape (see <c>docs/process/quality-gates.md</c> → "A guard
/// that reads source must distinguish a declaration from a mention"): a comment is one
/// kind of mention, same-line prose is another.
///
/// A cell that declares neither a route nor <c>none</c> is reported rather than skipped.
/// Position-based parsing fails silently when the position changes, and silence in a
/// guard reads as a pass — so reformatting the table cannot quietly switch it off.</para>
///
/// <para><b>#3631 — CANON IS WRITTEN BEFORE CODE, AND THIS GUARD FORBADE THE FIRST HALF.</b>
/// <c>AGENTS.md</c> requires the canon spec to be updated <i>spec-first, BEFORE writing code</i>,
/// and a new page's spec therefore lands with no <c>@page</c> anywhere — which read here as the
/// drift the guard exists to catch. The two are not the same thing at all: one is a spec whose
/// route was renamed or deleted out from under it, the other is a spec whose route has not been
/// built <i>yet</i>, deliberately, as a tracked step. The rule and the guard disagreed, and the
/// guard won by default; the price was that a canon-only PR could not go green, so the canon
/// would have had to arrive with the code it is supposed to precede.
///
/// So a spec may declare its page <c>not yet created</c> — in the <c>**Page file**</c> cell, which
/// is the metadata position that describes the code artifact, and only with the issue that builds
/// it: <c>| **Page file** | `…/StudioPublicHomePage.razor` — **not yet created** (#3629) |</c>. That
/// is where an author writes it unprompted, which is how this spec already read before the guard was
/// consulted at all. Same discipline as a
/// <c>[Fact(Skip=…)]</c>, which the repository already requires to carry a <c>#N</c>: a bare
/// keyword would be the "any spec may opt out" escape hatch this guard was written to refuse,
/// and a number makes the exception answerable to something.
///
/// It is also SELF-CLEARING, which is what keeps it from becoming a permanent silencer: once
/// the route exists, the marker is itself an offence. Without that half, a page built and later
/// deleted would keep its marker and the guard would stay quiet about exactly the drift it is
/// for — the exception outliving its reason, which is how a guard goes advisory without anyone
/// deciding that it should.</para>
/// </summary>
public sealed class PageSpecRouteGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();
    private static readonly string PagesDocs = Path.Combine(RepoRoot, "docs", "ui", "pages");
    private static readonly string ComponentsRoot =
        Path.Combine(RepoRoot, "src", "Web", "FlowOS.Web", "Components", "Pages");
    private static readonly string WwwRoot =
        Path.Combine(RepoRoot, "src", "Web", "FlowOS.Web", "wwwroot");

    private static readonly Regex PageDirective =
        new(@"@page\s+""([^""]+)""", RegexOptions.Compiled);
    private static readonly Regex RouteMetaLine =
        new(@"\*\*Routes?\*\*", RegexOptions.Compiled);

    // The declaration, and only the declaration: a backticked path at the HEAD of the route
    // cell. Anchoring to `**Route** |` is what makes this positional — a second backtick later
    // on the line cannot match, because the anchor has already been consumed.
    private static readonly Regex DeclaredRouteCell =
        new(@"\*\*Routes?\*\*\s*\|\s*`(/[^`]*)`", RegexOptions.Compiled);

    // The one legitimate way to declare no route at all: `| **Route** | none — ... |`
    // (account/settings is a conceptual path whose only literal route is a deep-link fallback).
    private static readonly Regex DeclaresNoRouteCell =
        new(@"\*\*Routes?\*\*\s*\|\s*none\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex Param =
        new(@"\{[^}]*\}", RegexOptions.Compiled);

    // #3631: the **Page file** cell — the metadata position that already describes the code artifact,
    // which is where an author writes this without being told to (Yoda had written exactly this line
    // in the /s/{Slug} spec before the guard was ever consulted). Read positionally, like the route
    // itself: only this cell's own text, never the rest of the row.
    private static readonly Regex PageFileCellBody =
        new(@"\*\*Page file\*\*\s*\|([^|]*)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // A stated intent AND the issue that builds it. Both halves are required: the words alone would be
    // the keyword escape hatch this guard refuses, and a bare number is prose.
    //
    // #4696 — the intent half accepts the ordinary English ways of writing one sentence, because it was
    // written to match two of them and main went red on a third. #4692's spec said «not yet **built** —
    // see Task #4690»: the meaning this guard asks for, exactly, and the author had no way to learn that
    // «built» was allowed only after «not» and before «yet». A guard that reads a sentence must accept
    // the sentence's variants or it is testing vocabulary, not intent — and the number, which is the half
    // that actually carries the weight, is unchanged.
    private static readonly Regex PlannedMarker =
        new(@"not\s+(?:yet\s+)?(?:created|built)(?:\s+yet)?\b[^#|]*#(\d+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    [Fact]
    public void EveryPageSpecRoute_ExistsInCode()
    {
        if (!Directory.Exists(PagesDocs))
            return;

        var known = Directory.EnumerateFiles(ComponentsRoot, "*.razor", SearchOption.AllDirectories)
            .Where(p => !IsBuildArtifact(p))
            .SelectMany(p => PageDirective.Matches(File.ReadAllText(p)))
            .Select(m => Normalize(m.Groups[1].Value))
            .ToHashSet(StringComparer.Ordinal);

        var offenders = new List<string>();
        foreach (var spec in Directory.EnumerateFiles(PagesDocs, "spec.md", SearchOption.AllDirectories))
        {
            var label = Path.GetRelativePath(RepoRoot, spec).Replace('\\', '/');
            offenders.AddRange(Offenders(label, File.ReadLines(spec), Exists));
        }

        bool Exists(string declared) => known.Contains(Normalize(declared)) || IsStaticBundle(declared);

        Assert.True(
            offenders.Count == 0,
            $"Page spec(s) declare routes with no matching @page directive — spec drifted from code:"
            + $"{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    /// <summary>
    /// The route a spec DECLARES, or null when it declares none. Only the head of the route
    /// cell is read; a backticked path anywhere after it is prose about some other route.
    /// </summary>
    internal static string? DeclaredRoute(string line)
    {
        var m = DeclaredRouteCell.Match(line);
        return m.Success ? m.Groups[1].Value : null;
    }

    /// <summary>
    /// The findings for one spec, expressed over lines and an existence predicate so the rule
    /// can be driven by fixtures instead of only by the repository it happens to be scanning.
    /// A guard whose logic is reachable only through the real tree can be proved to stay quiet,
    /// never to still speak — which is the failure this narrowing had to avoid.
    /// </summary>
    internal static IReadOnlyList<string> Offenders(
        string specLabel, IEnumerable<string> lines, Func<string, bool> routeExists)
    {
        var offenders = new List<string>();
        var all = lines as IReadOnlyList<string> ?? lines.ToList();
        var plannedBy = PlannedBy(all);

        foreach (var line in all.Where(l => RouteMetaLine.IsMatch(l)))
        {
            var declared = DeclaredRoute(line);
            if (declared is null)
            {
                // Not "no route" — "no route AND not the documented way of saying so". Skipping
                // here instead would let a reformatted cell disable the check with no failure.
                if (!DeclaresNoRouteCell.IsMatch(line))
                    offenders.Add(
                        $"{specLabel}: the **Route** cell declares neither a `/route` at its head nor `none` "
                        + $"— the guard reads the metadata position, so this route is UNCHECKED: {line.Trim()}");
                continue;
            }

            if (!routeExists(declared))
            {
                // #3631: not built YET is a different claim from drifted, and only when it names the
                // issue that builds it.
                if (plannedBy is null)
                    offenders.Add(
                        $"{specLabel}: declares `{declared}` (no matching @page, and no static bundle under wwwroot). "
                        + "If the canon is deliberately ahead of the code, say so in the **Page file** cell and name "
                        + "the issue that builds it: `… — not yet created (#N)`.");
            }
            else if (plannedBy is not null)
            {
                // The self-clearing half. An exception that outlives its reason silences the guard for
                // the route it was granted to, forever.
                offenders.Add(
                    $"{specLabel}: declares `{declared}` as not built yet (#{plannedBy}), but the route EXISTS — "
                    + "drop the marker, or the guard stays quiet about this route if it is ever removed.");
            }
        }

        return offenders;
    }

    /// <summary>
    /// The issue a spec names as the one that will create its page file, or null when it makes no
    /// such claim. Read from the <c>**Page file**</c> cell only, and only when the words and a
    /// <c>#N</c> appear together in it.
    /// </summary>
    internal static string? PlannedBy(IEnumerable<string> lines)
    {
        foreach (var line in lines)
        {
            var cell = PageFileCellBody.Match(line);
            if (!cell.Success) continue;

            var m = PlannedMarker.Match(cell.Groups[1].Value);
            if (m.Success) return m.Groups[1].Value;
        }

        return null;
    }

    [Theory]
    // The ordinary case: the cell is the route and nothing else.
    [InlineData("| **Route** | `/admin/settings` |", "/admin/settings")]
    // Prose follows the declaration on the same line — the real admin/schedule spec. The two
    // form routes named after the em-dash are MENTIONS: they belong to other specs.
    [InlineData("| **Route** | `/admin/schedule` — **a redirect, not a screen**. The create/edit forms (`/admin/schedule/new`, `/admin/schedule/{SlotId:guid}/edit`) are unchanged (page-canon §6). |", "/admin/schedule")]
    // The failure this issue was filed for: a route named because it was REMOVED.
    [InlineData("| **Route** | `/practitioner/calendar` — replaces `/admin/schedule/legacy`, deleted in #3067 |", "/practitioner/calendar")]
    // account/settings: declares nothing, then mentions a deep-link fallback in prose.
    [InlineData("| **Route** | none — conceptual path only, see Purpose; the one literal route under this path is `/account/settings/security` (a deep-link fallback) |", null)]
    public void DeclaredRoute_ReadsTheMetadataPositionAndNotTheProse(string line, string? expected)
        => Assert.Equal(expected, DeclaredRoute(line));

    [Fact]
    public void ARemovedRouteMentionedInProse_IsNotEnforced()
    {
        var line = "| **Route** | `/practitioner/calendar` — replaces `/admin/schedule/legacy`, deleted in #3067 |";

        // Only the declared route is asked about; the removed one is never looked up.
        Assert.Empty(Offenders("fixture/spec.md", [line], r => r == "/practitioner/calendar"));
    }

    [Fact]
    public void AGenuinelyMissingRoute_IsStillReported()
    {
        // The narrowing must not have bought its silence by going blind: a spec whose OWN
        // declared route does not exist is the whole point of the guard and still fails.
        var offenders = Offenders("fixture/spec.md", ["| **Route** | `/admin/never-built` |"], _ => false);

        Assert.Single(offenders);
        Assert.Contains("/admin/never-built", offenders[0]);
    }

    [Fact]
    public void ARouteCellInAnUnreadableShape_FailsRatherThanGoesQuiet()
    {
        // Bold-wrapping the path moves it off the metadata position. The route is then unchecked,
        // so the guard must say so — a positional parser's silence would otherwise read as a pass.
        var offenders = Offenders("fixture/spec.md", ["| **Route** | **`/admin/settings`** |"], _ => true);

        Assert.Single(offenders);
        Assert.Contains("UNCHECKED", offenders[0]);
    }

    // ---- #3631: canon ahead of code ----

    private static readonly string[] SpecAheadOfCode =
    [
        "| **Route** | `/s/{Slug}` |",
        "| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Public/StudioPublicHomePage.razor` — **not yet created** (#3629) |",
    ];

    [Fact]
    public void ARouteNotBuiltYet_IsAllowedWhenTheSpecNamesTheIssueThatBuildsIt()
        => Assert.Empty(Offenders("fixture/spec.md", SpecAheadOfCode, _ => false));

    // #4696 — the four ways a person actually writes this sentence. The first is the one the guard was
    // built around; the second is what #4692 wrote and what turned main red. Driven as a theory rather
    // than added as a fifth one-off fixture, so the next phrasing is a data row and not an incident.
    [Theory]
    [InlineData("**not yet created** (#3629)")]
    [InlineData("not yet built — see Task #4690")]
    [InlineData("not built yet (#4690)")]
    [InlineData("not created yet — #4690")]
    public void ARouteNotBuiltYet_IsAllowedInAnyOrdinaryPhrasing_SoLongAsItNamesTheIssue(string pageFileCell)
    {
        var offenders = Offenders(
            "fixture/spec.md",
            ["| **Route** | `/admin/analytics` |", $"| **Page file** | {pageFileCell} |"],
            _ => false);

        Assert.Empty(offenders);
    }

    // The control on the widening: the same four phrasings WITHOUT an issue number stay offences. This is
    // what keeps the change above from being "accept anything that sounds like a plan".
    [Theory]
    [InlineData("**not yet created**")]
    [InlineData("not yet built — see the analytics task")]
    [InlineData("not built yet")]
    [InlineData("not created yet")]
    public void ARouteNotBuiltYet_InAnyPhrasing_StillNeedsTheIssue(string pageFileCell)
    {
        var offenders = Offenders(
            "fixture/spec.md",
            ["| **Route** | `/admin/analytics` |", $"| **Page file** | {pageFileCell} |"],
            _ => false);

        Assert.Single(offenders);
        Assert.Contains("/admin/analytics", offenders[0]);
    }

    [Fact]
    public void ARouteNotBuiltYet_WithNoIssueNamed_IsStillReported()
    {
        // The control on the exception itself: the words alone are the keyword escape hatch this
        // guard refuses, so without a #N nothing changes and the route is still an offence.
        var offenders = Offenders(
            "fixture/spec.md",
            ["| **Route** | `/s/{Slug}` |", "| **Page file** | `StudioPublicHomePage.razor` — not yet created |"],
            _ => false);

        Assert.Single(offenders);
        Assert.Contains("/s/{Slug}", offenders[0]);
    }

    [Fact]
    public void TheMarker_ExpiresOnceTheRouteExists()
    {
        // Self-clearing: an exception that survives its reason would silence the guard for this
        // route permanently — including the day the page is deleted.
        var offenders = Offenders("fixture/spec.md", SpecAheadOfCode, _ => true);

        Assert.Single(offenders);
        Assert.Contains("EXISTS", offenders[0]);
    }

    [Fact]
    public void TheMarkerIsReadFromThePageFileCellOnly_NotFromProseElsewhereInTheSpec()
    {
        // The same declaration-vs-mention rule #3063 established for the route itself: a sentence in
        // the body saying some page is not yet created must not exempt this spec's own route.
        var offenders = Offenders(
            "fixture/spec.md",
            [
                "| **Route** | `/admin/never-built` |",
                "The sibling studio page is not yet created (#3629), so this cell links nowhere for now.",
            ],
            _ => false);

        Assert.Single(offenders);
        Assert.Contains("/admin/never-built", offenders[0]);
    }

    /// <summary>
    /// A declared path counts as real when it resolves to a directory under <c>wwwroot</c> —
    /// e.g. <c>/telegram-miniapp/?t=&lt;tenantId&gt;</c> → <c>wwwroot/telegram-miniapp</c>. The query
    /// string and any placeholder are dropped first; what must exist is the bundle, not the
    /// parameters a caller passes it.
    /// </summary>
    private static bool IsStaticBundle(string declared)
    {
        var path = declared.Split('?')[0].Split('#')[0].Trim('/');
        if (path.Length == 0 || path.Contains(".."))
            return false;

        return Directory.Exists(Path.Combine(WwwRoot, path.Replace('/', Path.DirectorySeparatorChar)));
    }

    private static string Normalize(string route)
    {
        var r = Param.Replace(route.Split('#')[0].TrimEnd('/'), "{}").ToLowerInvariant();
        return r.Length == 0 ? "/" : r;
    }

    private static bool IsBuildArtifact(string path) =>
        path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
        || path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}");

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
