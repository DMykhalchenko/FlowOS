using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// #10944 (owner 19.11; D52-K1, D52-K20, component-canon §4d) — the action of a sheet is the round key(s) of its dock, never a button in the body. A FlowSheet either hides the dock itself (HidesDock — a picker,
// or a sheet that draws its own ActionRow Variant="dock") or brings dock keys (Dock.Enter / EnterOver). A file that opens a FlowSheet, has NO such mechanism and draws a button that reads as the
// sheet's action is a body button.
//
// This is a HEURISTIC over the source text (a class or type that says confirm / primary / save / submit / cta / go / send / create), a ratchet and not a verdict: the allowlist below is the first-pass list from
// the #10828 audit, it can only SHRINK — move a site to dock keys and delete its line. A new sheet with a body action button fails here.
public sealed class FlowSheetBodyActionGuardTests
{
    private static readonly Regex Sheet = new(@"<FlowSheet[\s>]", RegexOptions.Compiled);
    private static readonly Regex OwnDock = new(@"HidesDock|EnterOver|Dock\.Enter\(|Variant=""dock""", RegexOptions.Compiled);
    private static readonly Regex ActionButton = new(@"<button[^>]*(class=""[^""]*(confirm|primary|save|submit|cta|go|send|create)[^""]*""|type=""submit"")", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly string[] Allowed =
    [
        "Pages/Platform/Billing/SubscriptionActionSheet.razor",
        "Pages/Platform/Outbox/OutboxSubscriberSheet.razor",
        "Pages/Platform/Practitioners/CatalogueHideSheet.razor",
        "Pages/Platform/Practitioners/OwnDisciplineTakedownSheet.razor",
        "Pages/Platform/Roles/PlatformRolesPage.razor",
        "Pages/Platform/Studios/StudioStatusSheet.razor",
        "Pages/Platform/Users/AccountControlSheet.razor",
        "Pages/Platform/Users/MergeAccountsSheet.razor",
        "Pages/Platform/Users/ReleaseEmptyDuplicateSheet.razor",
        "Pages/Platform/Users/TelegramBindingRevokeSheet.razor",
        "Pages/Practitioner/VenuesPage.razor",
    ];

    [Fact]
    public void ASheetWithNoDockOfItsOwn_DrawsNoActionButtonInItsBody_ExceptTheShrinkingList()
    {
        var root = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components");
        var found = Directory.EnumerateFiles(root, "*.razor", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Select(f => (Path: Path.GetRelativePath(root, f).Replace('\\', '/'), Text: File.ReadAllText(f)))
            .Where(f => Sheet.IsMatch(f.Text) && !OwnDock.IsMatch(f.Text) && ActionButton.IsMatch(f.Text))
            .Select(f => f.Path)
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToList();

        var added = found.Except(Allowed).ToList();
        Assert.True(added.Count == 0, "A FlowSheet with an action button in its body and no dock keys (the action is a round key of the sheet's dock, D52-K20): " + string.Join(", ", added));

        var stale = Allowed.Except(found).ToList();
        Assert.True(stale.Count == 0, "Fixed or removed — delete these from the allowlist, it only shrinks: " + string.Join(", ", stale));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }
}
