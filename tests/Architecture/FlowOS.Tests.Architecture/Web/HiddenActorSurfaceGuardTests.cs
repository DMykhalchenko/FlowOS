namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #9975, DEC-139 — every place under <c>src</c> that decides «this practitioner is public» by <c>PractitionerStatus.Active</c> either consults the hiding projection or is on a named list with the reason it need not.
/// </summary>
/// <remarks>
/// <para>
/// Why the status is the handle: a hide does not change the status (DEC-139 item 1 — it sits OVER the person's own settings), so a surface that reads only <c>Active</c> shows a hidden person and nothing in it looks wrong.
/// That is how a recorded hide stayed «not in force» on every public surface (baseline G3). A new surface that copies the old predicate fails here until someone decides.
/// </para>
/// <para>
/// A ratchet, not a census: <see cref="Pending"/> names the surfaces that still wait for their layer of the stack (#9975) and may only shrink — an entry that now consults the projection fails, so it is deleted;
/// the last layer empties it. <see cref="NotASurface"/> are decided and stay.
/// </para>
/// </remarks>
public sealed class HiddenActorSurfaceGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    // What counts as consulting the projection: the repository's shared exclusion, or the module port a Web client reads directly.
    private static readonly string[] Consults = ["ExcludedFromListsAsync", "IPractitionerHiddenActors", "ISchedulingHiddenActors"];

    // Decided: these read the status for a reason that is not a public list.
    private static readonly Dictionary<string, string> NotASurface = new(StringComparer.Ordinal)
    {
        ["src/Modules/Practitioner/FlowOS.Modules.Practitioner.Domain/Aggregates/PractitionerProfile.cs"] = "the aggregate's own state machine",
        ["src/Modules/Practitioner/FlowOS.Modules.Practitioner.Infrastructure/PlatformAdmin/PlatformAdminPractitionerRepository.cs"] = "the operator's directory: the operator must see every profile, hidden ones above all",
        ["src/Modules/Practitioner/FlowOS.Modules.Practitioner.Application/Queries/GetPublicProfileBySlugQuery.cs"] = "the direct /p link keeps working for a catalogue-hidden practitioner (DEC-139 item 4)",
        ["src/Web/FlowOS.Web/Middleware/PublicSurfaceExistenceMiddleware.cs"] = "the same direct link: a hidden profile still exists at its own address (DEC-139 item 4)",
        ["src/Modules/Practitioner/FlowOS.Modules.Practitioner.Application/Commands/InviteCollaborationCommand.cs"] = "a command on a profile the studio already named, not a public list",
        ["src/Web/FlowOS.Web.UI/Components/AccountSurface.cs"] = "the signed-in person's own account menu, not a list others read",
        ["src/Web/FlowOS.Web/Profile/ProfileHeroClient.cs"] = "the person's own profile page header",
        ["src/Web/FlowOS.Web/Components/Pages/Platform/Practitioners/PractitionersPage.razor"] = "the operator page that sets the hide",
        ["src/Modules/Practitioner/FlowOS.Modules.Practitioner.Infrastructure/Persistence/EfTeacherSignupReader.cs"] = "the operator's activation cohorts count every teacher who signed up, hidden ones included, and show sums only, never a profile (#11814)",
        ["src/Web/FlowOS.Web/Leasing/HostLeaseClient.cs"] = "an authenticated studio screen: the host sees the grantee of its own lease, with a link to a profile it already knows",
        ["src/Web/FlowOS.Web/Leasing/SpaceHallsClient.cs"] = "an authenticated studio screen: the link to the teacher who asked is the direct /p link, asked of GetPublicProfileBySlugHandler, which drops a locked account (#13164)",
        ["src/Web/FlowOS.Web/Scheduling/LeaderCardClient.cs"] = "an authenticated studio screen: the page of a leader on the space's own roster; the direct /p link is asked of GetPublicProfileBySlugHandler (#13737)",
    };

    // Waiting for its layer of #9975. Shrinks; empty at the last layer — layer 3 (#9975) moved the three public clients onto the projection and decided the lease row below.
    private static readonly Dictionary<string, string> Pending = new(StringComparer.Ordinal)
    {
    };

    [Fact]
    public void EverySiteThatReadsTheActiveStatusConsultsTheProjectionOrIsDecided()
    {
        var undecided = Sites()
            .Where(s => !s.Consults && !NotASurface.ContainsKey(s.Path) && !Pending.ContainsKey(s.Path))
            .Select(s => s.Path)
            .ToList();

        Assert.True(
            undecided.Count == 0,
            "These read PractitionerStatus.Active without consulting the hiding projection (IPractitionerHiddenActors / ExcludedFromListsAsync), so a hidden person shows there (DEC-139, #9975). "
            + "Consult it, or add the file to NotASurface with the reason:\n" + string.Join("\n", undecided));
    }

    [Fact]
    public void EverySurfaceDecidesPublicByTheOnePredicate_NotByTheRawStatus()
    {
        // #9974 — «public» is PractitionerProfile.IsLinkable (Active and not a phone-shaped slug). A surface that reads the raw status links to a phone number.
        var rawOnly = Sites()
            .Where(s => !NotASurface.ContainsKey(s.Path))
            .Where(s => !File.ReadAllText(Path.Combine(RepoRoot, s.Path)).Contains("IsLinkable", StringComparison.Ordinal))
            .Select(s => s.Path)
            .ToList();

        Assert.True(rawOnly.Count == 0, "These decide «public» by the raw PractitionerStatus.Active; use PractitionerProfile.IsLinkable (#9974):\n" + string.Join("\n", rawOnly));
    }

    [Fact]
    public void ThePendingListOnlyShrinks_AnEntryThatNowConsultsOrNoLongerExistsIsDeleted()
    {
        var sites = Sites().ToDictionary(s => s.Path, s => s.Consults);
        var stale = Pending.Keys.Where(path => !sites.TryGetValue(path, out var consults) || consults).ToList();

        Assert.True(stale.Count == 0, "These Pending entries are done or gone — delete them from the list:\n" + string.Join("\n", stale));
    }

    [Fact]
    public void ADecidedFileThatNoLongerReadsTheStatusIsDeleted()
    {
        var sites = Sites().Select(s => s.Path).ToHashSet(StringComparer.Ordinal);
        var stale = NotASurface.Keys.Where(path => !sites.Contains(path)).ToList();

        Assert.True(stale.Count == 0, "These NotASurface entries read no status any more — delete them:\n" + string.Join("\n", stale));
    }

    [Fact]
    public void ThePractitionerRepositoryExcludesHiddenActorsInEveryListRead()
    {
        var text = File.ReadAllText(Path.Combine(RepoRoot, "src/Modules/Practitioner/FlowOS.Modules.Practitioner.Infrastructure/Persistence/EfPractitionerProfileRepository.cs"));

        // The three list reads (by discipline, the public profiles, the search) each take the shared exclusion and return nothing while the projection is not ready. GetByActorIdsAsync is NOT one of them: it resolves
        // people a caller already knows (conversations, collaboration candidates), so the public Discover fallback asks GetPractitionersByActorIdsQuery(PublicOnly) instead.
        Assert.Equal(3, CountOf(text, "await ExcludedFromListsAsync("));
        Assert.Equal(3, CountOf(text, "if (!ready)"));
    }

    private static IEnumerable<(string Path, bool Consults)> Sites()
    {
        var src = Path.Combine(RepoRoot, "src");
        foreach (var file in WebSources.Enumerate(src, "*.*", SearchOption.AllDirectories).Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal)))
        {
            var normalized = file.Replace('\\', '/');
            if (normalized.Contains("/obj/", StringComparison.Ordinal) || normalized.Contains("/bin/", StringComparison.Ordinal) || normalized.Contains("/Migrations/", StringComparison.Ordinal))
                continue;

            var text = File.ReadAllText(file);
            // #9974 — a site that asks IsLinkable (Active and a non-phone slug) is still a site that decides «public»: the hiding projection is as much its business as before.
            if (!text.Contains("PractitionerStatus.Active", StringComparison.Ordinal) && !text.Contains("IsLinkable", StringComparison.Ordinal))
                continue;

            yield return (WebSources.Relative(RepoRoot, file).Replace('\\', '/'), Consults.Any(c => text.Contains(c, StringComparison.Ordinal)));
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
