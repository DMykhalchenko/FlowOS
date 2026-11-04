// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #9462 (page-canon §2, owner 2026-11-03): a page whose body is a list keeps its head under the app header and only its rows scroll. ONE mechanism does it
/// (<c>.flow-list-page</c> / <c>.flow-list-head</c> / <c>.flow-list-scroll</c> in app.css), and this guard holds the rule so the next list page cannot forget it.
/// <para>
/// <c>Baselines/list-pages.txt</c> is the register of the pages of the list kind: <c>migrated</c> ones must carry the mechanism on their root, <c>pending</c> ones are the
/// migration still to do and the list only shrinks, <c>exempt</c> ones look like a list to the scan and are not one (the note says why). A page of the list kind that is in neither state is a page the register does not know: add it as <c>migrated</c>.
/// </para>
/// <para>
/// "Of the list kind" is read from the markup: a page under the app's own folders (<see cref="ScopedFolders"/>) that declares a list (<c>role="list"</c>, a <c>*-list</c> class or a
/// <c>&lt;ul&gt;</c>). A page that draws its list in a child component (the messages page) is not seen by the scan — it is in the register because it was named, not because it was found.
/// The operator pages under Platform/ and the public pages are not the app's lists and are outside the register.
/// </para>
/// </summary>
public sealed class ListPageMechanismGuardTests
{
    private const string Mechanism = "flow-list-page";

    /// <summary>The ceiling of pending pages. Lower it with every page that is migrated; it never rises.</summary>
    private const int PendingCeiling = 12;

    private static readonly string Root = FindRepoRoot();

    private static readonly string PagesRoot = Path.Combine(Root, "src", "Web", "FlowOS.Web", "Components", "Pages");

    private static readonly string[] ScopedFolders = ["Admin", "Notifications", "Practitioner", "Settings", "Student"];

    private static readonly Regex RazorComments = new(@"@\*.*?\*@", RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex ListRegion = new(@"role=""list""|class=""[^""]*-list[ ""]|<ul[ >]", RegexOptions.Compiled);

    [Fact]
    public void EveryRegisteredPage_IsAFile_WithAStatusWeKnow()
    {
        var register = LoadRegister();

        Assert.NotEmpty(register);
        foreach (var (page, status) in register)
        {
            Assert.True(File.Exists(PathOf(page)), $"{page} is in Baselines/list-pages.txt but is not a file — remove the line.");
            Assert.True(status is "migrated" or "pending" or "exempt", $"{page}: the status `{status}` is not `migrated`, `pending` or `exempt`.");
        }
    }

    [Fact]
    public void EveryMigratedPage_CarriesTheMechanismOnItsRoot()
    {
        var withoutIt = LoadRegister()
            .Where(kv => kv.Value == "migrated")
            .Select(kv => kv.Key)
            .Where(page => !RazorComments.Replace(File.ReadAllText(PathOf(page)), string.Empty).Contains(Mechanism, StringComparison.Ordinal))
            .ToList();

        Assert.True(
            withoutIt.Count == 0,
            $"These pages are registered as migrated but their markup does not use `{Mechanism}` (page-canon §2: the head stays, only the rows scroll):"
            + $"{Environment.NewLine}{string.Join(Environment.NewLine, withoutIt)}");
    }

    [Fact]
    public void PendingPages_NeverGrow_AndTheBaselineIsLoweredWhenOneIsMigrated()
    {
        var pending = LoadRegister().Count(kv => kv.Value == "pending");

        Assert.True(pending <= PendingCeiling, $"{pending} pages are pending, the ceiling is {PendingCeiling}: a new list page is registered as `migrated`, not `pending`.");
        Assert.True(
            pending == PendingCeiling,
            $"Only {pending} pages are pending — good; lower {nameof(PendingCeiling)} to {pending} in this test so the list can only shrink.");
    }

    [Fact]
    public void APageOfTheListKind_IsRegistered()
    {
        var register = LoadRegister();
        var unknown = ListKindPages().Where(page => !register.ContainsKey(page)).ToList();

        Assert.True(
            unknown.Count == 0,
            "These pages declare a list but are not in Baselines/list-pages.txt. A list page keeps its head and scrolls only its rows (page-canon §2, #9462): "
            + $"use `{Mechanism}` / `flow-list-head` / `flow-list-scroll` and register it as `migrated`:{Environment.NewLine}{string.Join(Environment.NewLine, unknown)}");
    }

    /// <summary>
    /// The control for the test above: "no unregistered list page" passes as well when the scan finds nothing at all, so it must be shown to see the lists it is
    /// meant to watch.
    /// </summary>
    [Fact]
    public void TheScan_SeesTheListPagesTheRegisterNames()
    {
        var found = ListKindPages().ToHashSet(StringComparer.Ordinal);

        Assert.Contains("Student/FeedPage.razor", found);
        Assert.Contains("Practitioner/CollaborationsPage.razor", found);
    }

    private static IEnumerable<string> ListKindPages() =>
        Directory.EnumerateFiles(PagesRoot, "*.razor", SearchOption.AllDirectories)
            .Select(file => file[(PagesRoot.Length + 1)..].Replace(Path.DirectorySeparatorChar, '/'))
            .Where(page => ScopedFolders.Contains(page.Split('/')[0], StringComparer.Ordinal))
            .Where(page =>
            {
                var text = File.ReadAllText(PathOf(page));
                return text.Contains("@page ", StringComparison.Ordinal)
                    && ListRegion.IsMatch(RazorComments.Replace(text, string.Empty));
            });

    private static Dictionary<string, string> LoadRegister()
    {
        var path = Path.Combine(Root, "tests", "Architecture", "FlowOS.Tests.Architecture", "Web", "Baselines", "list-pages.txt");
        var register = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in File.ReadAllLines(path))
        {
            if (line.Length == 0 || line[0] == '#')
                continue;

            var parts = line.Split('\t');
            register[parts[0]] = parts[1];
        }

        return register;
    }

    private static string PathOf(string page) => Path.Combine(PagesRoot, page.Replace('/', Path.DirectorySeparatorChar));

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
