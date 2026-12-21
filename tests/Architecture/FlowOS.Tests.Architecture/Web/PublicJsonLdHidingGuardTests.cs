namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #9977, DEC-139 — no JSON-LD on a public page names a person who is hidden. The markup is what search and AI answers read, so it is held to the hide more strictly than the HTML: a class stays on a catalogue-hidden
/// teacher's studio page (DEC-139 item 4), but the structured data does not name them as its performer.
/// </summary>
/// <remarks>
/// <para>
/// A ratchet over the places where JSON-LD can name a person: <c>JsonLdSchemas.ProfilePage</c> (the person's OWN page — the direct link keeps working at the Catalogue level) and the <c>performer</c> of an <c>Event</c>.
/// A new caller of either, or a new «Person» node written anywhere else under <c>src</c>, fails here until someone decides, in <see cref="PersonOwnPage"/> or <see cref="EventListCallers"/>, how the hide reaches it.
/// </para>
/// <para>
/// Textual, like <see cref="HiddenActorSurfaceGuardTests"/>: it pins WHERE a person can be named and that the performer branch asks the nameable flag the Web client sets from the hiding projection; what the flag does is proved by
/// <c>PublicScheduleClientTeacherAvatarTests</c> (marking) and <c>EventListJsonLdTests</c> (the performer is withheld).
/// </para>
/// </remarks>
public sealed class PublicJsonLdHidingGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    // The person's own page: the Person node names the owner of the page, and a catalogue hide keeps that page answering (item 4). Whether it must answer at all for a locked account is #5976's.
    private static readonly Dictionary<string, string> PersonOwnPage = new(StringComparer.Ordinal)
    {
        ["src/Web/FlowOS.Web/Components/Pages/Public/PractitionerPublicProfilePage.razor"] = "the person's own page; a catalogue hide keeps it answering (DEC-139 item 4)",
    };

    // Callers of the Event list: the classes it names come from the public class calendar (Everywhere filtered at the handler) and the performer is gated by InstructorNameableInMarkup, set from the hiding projection.
    private static readonly Dictionary<string, string> EventListCallers = new(StringComparer.Ordinal)
    {
        ["src/Web/FlowOS.Web/Components/Pages/Public/StudioClassesPage.razor"] = "the studio's classes: from GetPublicClassCalendar, the performer behind InstructorNameableInMarkup",
    };

    // Callers of the single Event (a class on its own booking page): the performer is behind the same flag, set by GetSlotDetailAsync from the projection.
    private static readonly Dictionary<string, string> SingleEventCallers = new(StringComparer.Ordinal)
    {
        ["src/Web/FlowOS.Web/Components/Pages/Public/BookingPage.razor"] = "the class's own booking page: the performer behind InstructorNameableInMarkup, set by GetSlotDetailAsync",
    };

    // Callers of the Article: it names an author, so each is decided. The practitioner's page answers only for a profile the lookup returns (a person hidden everywhere is not returned); the space's page names the space, not a person.
    private static readonly Dictionary<string, string> ArticleCallers = new(StringComparer.Ordinal)
    {
        ["src/Web/FlowOS.Web.UI/Components/Pages/Public/PlatformContentPublicPage.razor"] = "a practitioner's page: the author is the profile the visibility-gated lookup returned; no profile, no page, no markup",
        ["src/Web/FlowOS.Web.UI/Components/Pages/Public/PublicContentPage.razor"] = "a space's page: the author is the space",
        ["src/Web/FlowOS.Web/Components/Pages/Public/GuidePage.razor"] = "a guide of the platform: the author is FlowOS itself (an Organization), no person; the classes it shows come from the catalogue, which hides what the hiding projection hides",
    };

    [Fact]
    public void EveryCallerOfTheArticleIsDecided()
    {
        var undecided = Files()
            .Where(f => f.Text.Contains("JsonLdSchemas.Article(", StringComparison.Ordinal) && !ArticleCallers.ContainsKey(f.Path))
            .Select(f => f.Path)
            .ToList();

        Assert.True(undecided.Count == 0, "These write an Article (and so an author) without a decision about the hide — add the file to ArticleCallers with the reason:\n" + string.Join("\n", undecided));
    }

    [Fact]
    public void EveryCallerOfTheSingleEventIsDecided()
    {
        var undecided = Files()
            .Where(f => f.Text.Contains("JsonLdSchemas.Event(", StringComparison.Ordinal) && !SingleEventCallers.ContainsKey(f.Path))
            .Select(f => f.Path)
            .ToList();

        Assert.True(undecided.Count == 0, "These write a single Event without a decision about the hide — add the file to SingleEventCallers with the reason:\n" + string.Join("\n", undecided));
    }

    [Fact]
    public void EveryCallerOfPersonMarkupIsDecided()
    {
        var undecided = Files()
            .Where(f => (f.Text.Contains("JsonLdSchemas.ProfilePage(", StringComparison.Ordinal) || f.Text.Contains("JsonLdSchemas.Person(", StringComparison.Ordinal)) && !PersonOwnPage.ContainsKey(f.Path))
            .Select(f => f.Path)
            .ToList();

        Assert.True(undecided.Count == 0, "These write a Person into JSON-LD without a decision about the hide — add the file to PersonOwnPage with the reason, or route it through the hiding projection:\n" + string.Join("\n", undecided));
    }

    [Fact]
    public void EveryCallerOfTheEventListIsDecided()
    {
        var undecided = Files()
            .Where(f => f.Text.Contains("JsonLdSchemas.EventList(", StringComparison.Ordinal) && !EventListCallers.ContainsKey(f.Path))
            .Select(f => f.Path)
            .ToList();

        Assert.True(undecided.Count == 0, "These write the Event list without a decision about the hide — add the file to EventListCallers with the reason:\n" + string.Join("\n", undecided));
    }

    [Fact]
    public void NoOtherFileWritesAPersonNodeIntoJsonLd()
    {
        var stray = Files()
            .Where(f => !f.Path.EndsWith("SEO/JsonLdSchemas.cs", StringComparison.Ordinal))
            .Where(f => f.Text.Contains("[\"@type\"] = \"Person\"", StringComparison.Ordinal))
            .Select(f => f.Path)
            .ToList();

        Assert.True(stray.Count == 0, "A Person node is written outside JsonLdSchemas, so the hide cannot reach it:\n" + string.Join("\n", stray));
    }

    [Fact]
    public void ThePerformerOfAnEventIsWrittenOnlyBehindTheNameableFlag_AndTheWebClientSetsItFromTheProjection()
    {
        var builder = File.ReadAllText(Path.Combine(RepoRoot, "src/Web/FlowOS.Web.UI/SEO/JsonLdSchemas.cs"));
        var client = File.ReadAllText(Path.Combine(RepoRoot, "src/Web/FlowOS.Web/Scheduling/PublicScheduleClient.cs"));

        // Every «performer» is written in a branch that asks the flag.
        var performerAt = builder.IndexOf("obj[\"performer\"]", StringComparison.Ordinal);
        Assert.True(performerAt > 0, "the Event list no longer writes a performer; update this guard");
        Assert.Contains("InstructorNameableInMarkup", builder[Math.Max(0, performerAt - 200)..performerAt], StringComparison.Ordinal);
        Assert.Equal(1, CountOf(builder, "obj[\"performer\"]"));

        // The client is what turns the hiding projection into the flag.
        Assert.Contains("InstructorNameableInMarkup = false", client, StringComparison.Ordinal);
        Assert.Contains("IPractitionerHiddenActors", client, StringComparison.Ordinal);

        // …and the booking page's single Event reads the flag GetSlotDetailAsync computes from the same projection.
        Assert.Contains("instructorNameable = !(await", client, StringComparison.Ordinal);
        Assert.Contains("instructorNameable);", client, StringComparison.Ordinal);
    }

    private static IEnumerable<(string Path, string Text)> Files()
    {
        var src = Path.Combine(RepoRoot, "src");
        foreach (var file in WebSources.Enumerate(src, "*.*", SearchOption.AllDirectories).Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal)))
        {
            var normalized = file.Replace('\\', '/');
            if (normalized.Contains("/obj/", StringComparison.Ordinal) || normalized.Contains("/bin/", StringComparison.Ordinal) || normalized.Contains("/Migrations/", StringComparison.Ordinal))
                continue;

            yield return (WebSources.Relative(RepoRoot, file).Replace('\\', '/'), File.ReadAllText(file));
        }
    }

    private static int CountOf(string text, string needle)
    {
        var count = 0;
        for (var i = text.IndexOf(needle, StringComparison.Ordinal); i >= 0; i = text.IndexOf(needle, i + needle.Length, StringComparison.Ordinal))
            count++;
        return count;
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
