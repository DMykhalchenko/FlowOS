// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace FlowOS.Tests.Architecture.Web;

// DEC-242 (D19-F1, #7411) — the term for adding a person or a space to one's favourites is «В обране» / «В обраному»; «Стежити», «Стежу», «Підписатися», «Слідкувати»
// and «Підписки» leave the UI, and «Підписка» stays only for the payment (Subscription). Five words were in use at once, and a sixth turned up in a failure
// message, because every surface was written by someone who had not read the others: only a scan sees all of the resources at once.
//
// The two lists below are the honest part. A key may keep an old word only while an APPROVED board still carries it — the board is the visual source, and a resource
// that disagrees with its board is a defect the other way round (owner ruling 2026-10-21). Each entry names that board and the issue that redraws it; the list may
// only shrink, which the second test enforces.
public sealed class FavoritesVocabularyGuardTests
{
    private static readonly string Localization = Path.Combine(FindRepoRoot(), "src/Web/FlowOS.Web/Resources/Localization");

    private static readonly Regex Ukrainian = new(@"\b(стеж|слідк|підписат|відписат)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex English = new(@"\bunfollow|\bfollow(s|ed|ing|er|ers)?\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // key (exact, or a prefix ending in '.') → why it is allowed
    private static readonly Dictionary<string, string> Allowed = new(StringComparer.Ordinal)
    {
        // Another meaning of the same words — not a follow at all.
        ["StudioClasses.SubscribeToCalendar"] = "subscribing to an iCal feed is a subscription, not a favourite",
        ["Subscription."] = "signing a document: «Підписати» / «Підписано»",
        ["AppearanceSettings.ThemeSystem"] = "«Follow system» — a theme setting",
        ["PrivacySettings."] = "«follow up by email»",
        ["Wizard.Series."] = "«this and the following classes»",
        ["Detail.LeaderAdd.Footnote"] = "«follow its rules»",

        // The host's own count of who added the space or the teacher (D19-C8): the host sees it, the public never does.
        ["MyStudents."] = "the host's view of who has them in favourites (D19-C8)",
        ["People."] = "the admin People page: the host's own list of followers and the block action (D19-C8)",
        ["PractitionerPublic.Followers."] = "the host's count; whether it may appear on a public page is #10471",

        // The calendar's role «Стежу» is on the approved boards RoleFilter, RoleFilterFollow, CalendarMonthFollow, DeskCalMonthFollow (DEC-377, 2026-10-22, after DEC-242).
        ["Calendar.RoleFollowing"] = "board RoleFilter: the role «Стежу» (DEC-377) — #10471",

        // Approved boards that still carry the old word and are to be redrawn: EventFollower («ви стежите», «Не стежити за …») and Favorites («за ким ви стежите»).
        ["EventFollower."] = "board EventFollower, ratified 2026-10-22 with «стежити» — #10471",
        ["Home.StudentBlock4Text"] = "board LandingStudent, owner 2026-11-14: «Стежте за викладачами» — #10471",
        ["Feed.Favorites.CalendarNote"] = "board Favorites: «за ким ви стежите» — #10471",
        ["Feed.Favorites.EmptyLine"] = "board FavoritesEmpty, owner 2026-12-02 (D52-X55): «Ви ще ні за ким не стежите» — #10471",
    };

    private static bool IsAllowed(string key) => Allowed.Keys.Any(a => a.EndsWith('.') ? key.StartsWith(a, StringComparison.Ordinal) : key == a);

    private static IEnumerable<(string File, string Key, string Value)> Entries(params string[] files)
    {
        foreach (var file in files)
            foreach (var data in XDocument.Load(Path.Combine(Localization, file)).Descendants("data"))
                yield return (file, data.Attribute("name")!.Value, data.Element("value")?.Value ?? string.Empty);
    }

    [Fact]
    public void NoUserFacingResourceUsesTheOldWordsForAFavourite()
    {
        var offenders = Entries("PublicResource.uk.resx", "SharedResource.uk.resx", "AdminResource.uk.resx")
            .Where(e => Ukrainian.IsMatch(e.Value) && !IsAllowed(e.Key))
            .Concat(Entries("PublicResource.resx", "SharedResource.resx", "AdminResource.resx")
                .Where(e => English.IsMatch(e.Value) && !IsAllowed(e.Key)))
            .Select(e => $"{e.File}  {e.Key} = {e.Value}")
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "These resources use a word DEC-242 removed («Стежити», «Стежу», «Підписатися», «Слідкувати», «Follow»…). The term is «В обране» / «В обраному» (en: favorites); «Підписка» is only the payment. "
            + "If an approved board still carries the word, name it in Allowed with the issue that redraws it.\n  " + string.Join("\n  ", offenders));
    }

    [Fact]
    public void EveryAllowedEntryStillMatchesAResource_SoTheListOnlyShrinks()
    {
        var keys = Entries(
                "PublicResource.uk.resx", "SharedResource.uk.resx", "AdminResource.uk.resx", "PublicResource.resx", "SharedResource.resx", "AdminResource.resx")
            .Where(e => Ukrainian.IsMatch(e.Value) || English.IsMatch(e.Value))
            .Select(e => e.Key)
            .ToList();

        var stale = Allowed.Keys
            .Where(a => !keys.Any(k => a.EndsWith('.') ? k.StartsWith(a, StringComparison.Ordinal) : k == a))
            .ToList();

        Assert.True(
            stale.Count == 0,
            "These Allowed entries no longer match any resource carrying an old word — remove them so the list keeps meaning what it says:\n  " + string.Join("\n  ", stale));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
