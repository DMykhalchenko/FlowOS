using System.Text.RegularExpressions;
using FlowOS.Tests.Architecture.Web;

namespace FlowOS.Tests.Architecture.Security;

/// <summary>
/// Guards #2762: a Web surface must not gate what it SHOWS on raw role membership.
///
/// <para>
/// <c>IClientPermissionCheck.IsAuthorizedAsync</c> answers "does this account hold the role ANYWHERE".
/// That is a different question from "is that facet the one active right now", and four surfaces answered
/// the first while meaning the second: a Student-active person was shown the Creator day-menu on their own
/// calendar, the studio's Колаборації row, a Host «Редагувати» key on a class they were reading as a
/// student, and (after F5) the Host profile hero while wearing the Teacher hat. Nobody forgot the rule —
/// each site DERIVED it again by hand, and most derived it wrong. So the rule stops being derivable:
/// <c>ActiveFacetRoles</c> is the only place that answers it, and this test fails the build for anyone who
/// asks the claims directly.
/// </para>
///
/// <para>
/// THE RULE (ruled with Tesseract, 2026-07-15 — a rule, deliberately, and not a list of exceptions, because
/// a list gets re-derived by hand and that is the defect): <b>a gate must look at what the effect looks
/// at.</b> «Створити заняття» acts as a facet, so it gates on the active facet. The
/// <c>collaboration.invited</c> switch acts on the PERSON — the mail arrives whatever hat they wear — so it
/// gates on membership. Gate it on the facet instead and you get the mirror defect: a setting that vanishes
/// while its effect keeps running. Both questions are on <c>ActiveFacetRoles</c> and both are named, so a
/// caller must CHOOSE which one it means rather than guess.
/// </para>
///
/// <para>
/// The allowlist below is the complete set of callers permitted to ask about mere membership without going
/// through the resolver, each with the reason it is genuinely asking "is this hat in the wardrobe". It is
/// meant to SHRINK (the <c>WebClientScopeIsolationGuardTests</c> idiom): an entry is a debt, not a licence.
/// </para>
/// </summary>
public sealed class ActiveFacetGateGuardTests
{
    // Path (relative to src/Web) → why this file may ask raw role membership.
    private static readonly Dictionary<string, string> Allowed = new(StringComparer.Ordinal)
    {
        // The two halves of the primitive itself: the wrapper over IAuthorizationService, and the resolver
        // that is the single legitimate reader of it.
        ["FlowOS.Web/Security/ClientPermissionCheck.cs"] = "the primitive being wrapped",
        ["FlowOS.Web.Contracts/Security/IClientPermissionCheck.cs"] = "the declaration of the primitive being wrapped",
        ["FlowOS.Web.UI/Components/ActiveFacetRoles.cs"] = "the resolver — the one place the question is answered",

        // The platform half of the same idiom (#3553). PlatformAdmin is authorization, not a facet —
        // FlowOSUser refuses to wear it (#2583, DEC-075) — so there is no active facet to compare
        // against and membership IS what the effect looks at: amending the platform's legal instruments
        // reaches the platform whatever hat the person wears. One entry, not one per page, because the
        // gate lives in this primitive and /platform/legal's two pages inject it.
        ["FlowOS.Web.UI/Security/PlatformAdminGate.cs"] = "the platform-admin resolver — PlatformAdmin is not a facet",

        // #5990 — the DEC-138 graded read (Support/Operator/Admin/Owner). Same reasoning as
        // PlatformAdminGate.cs directly above: none of the four levels is a facet (DEC-075), so
        // membership is the right question. One entry, not one per page/client that injects it —
        // #5988 reuses the same primitive rather than deriving its own.
        ["FlowOS.Web.UI/Security/PlatformRoleGate.cs"] = "the graded platform-role resolver — DEC-138 levels are not facets",

        // The two legitimate askers: which hats are in the wardrobe, and which can still be put on.
        ["FlowOS.Web.UI/Components/Layout/MainLayout.razor"] = "builds the facet switcher — must list every held facet",
        ["FlowOS.Web/Components/Pages/Account/ActivateFacetPage.razor"] = "facet activation — which facets are not yet held",

        // A route gate, not a surface gate: "has this person set up ANY facet at all", used to skip the
        // student onboarding wall. A teacher who never filled in student discipline preferences is not an
        // un-onboarded student, whichever hat they are wearing — so membership is the right question.

        // A route gate, not a surface gate: "has this person already completed the studio-setup wizard",
        // same shape as the route gates above. #4743 — a Teacher collaborating in another tenant carries a
        // tenant_id claim but not the Host role, and must still reach the wizard; a person who already holds
        // Host must not run it again, whichever facet they happen to be wearing right now. IsActiveAsync
        // would wrongly re-admit a Teacher-active Host to the wizard on every visit — membership is the
        // right question here, not "is Host the active facet".
        ["FlowOS.Web.UI/Components/Pages/Onboarding/HostOnboardingPage.razor"] = "route gate: has this person already completed studio setup, regardless of active facet",
    };

    [Fact]
    public void WebSurfaces_DoNotGateOnRawRoleMembership()
    {
        var webRoot = Path.Combine(FindRepoRoot(), "src", "Web");
        var offenders = new List<string>();

        var files = WebSources.Enumerate(webRoot, "*.razor", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(webRoot, "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

        foreach (var file in files)
        {
            var relative = Relative(webRoot, file);
            if (Allowed.Keys.Any(a => relative.EndsWith(a, StringComparison.Ordinal)))
                continue;

            if (AsksRawRoleMembership(File.ReadAllText(file)))
                offenders.Add(relative);
        }

        Assert.True(
            offenders.Count == 0,
            "Web surfaces ask the claims directly whether an account HOLDS a role. That is not the question a "
                + "surface asks — it asks which facet is ACTIVE (#2762). Inject ActiveFacetRoles and call "
                + "IsActiveAsync (for anything the active facet does) or HoldsAsync (for anything whose effect "
                + "reaches the PERSON regardless of facet). A gate must look at what the effect looks at:\n"
                + string.Join("\n", offenders));
    }

    // D52-N1 / DEC-395 / #9332 — there is no active role. The state, the stored choice and the question «is this facet the one worn right now» are gone;
    // this fails the build for anyone who brings one back, which is the cheapest way a removed mode stays removed.
    [Fact]
    public void WebSurfaces_DoNotBringBackAnActiveFacet()
    {
        var webRoot = Path.Combine(FindRepoRoot(), "src", "Web");
        var banned = new Regex(@"\b(ActiveFacetState|IActiveFacetClient|ActiveFacetClient|IsActiveAsync|EffectiveRolesAsync)\b|\.SetFacet\s*\(");
        var offenders = WebSources.Enumerate(webRoot, "*.razor", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(webRoot, "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => banned.IsMatch(StripComments(File.ReadAllText(f))))
            .Select(f => Relative(webRoot, f))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "A Web surface reads or sets an active facet again. There is none (D52-N1): ask what the person HOLDS (ActiveFacetRoles.HoldsAsync / HeldRolesAsync), "
                + "the default view (DefaultViewRolesAsync) or the cell's own view (RolesForFacetAsync):\n" + string.Join("\n", offenders));
    }

    [Theory]
    [InlineData("var f = await FacetRoles.IsActiveAsync(user, AppFacet.Host);", true)]
    [InlineData("Facets.SetFacet(AppFacet.Teacher);", true)]
    [InlineData("@inject ActiveFacetState Facets", true)]
    [InlineData("await FacetRoles.HoldsAsync(user, AppFacet.Host);", false)]
    [InlineData("// ActiveFacetState was removed in #9332", false)]
    public void TheBannedShapes_AreDetected_AndCommentsAreNot(string line, bool expected) =>
        Assert.Equal(expected, Regex.IsMatch(StripComments(line), @"\b(ActiveFacetState|IActiveFacetClient|ActiveFacetClient|IsActiveAsync|EffectiveRolesAsync)\b|\.SetFacet\s*\("));

    private static string StripComments(string text) =>
        Regex.Replace(Regex.Replace(text, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline), @"//[^\n]*", string.Empty);

    private static bool AsksRawRoleMembership(string text) => Regex.IsMatch(text, @"\bIsAuthorizedAsync\s*\(");

    // A guard whose teeth are never demonstrated is the #2545 defect wearing a green tick: the suite asserts
    // what the rule SAYS and never that anyone is stopped by it. The scan above passes today because every
    // offender is fixed or allowlisted — which is indistinguishable, from the outside, from a scan that
    // matches nothing at all. So the detector is asserted directly, on both answers.
    [Theory]
    [InlineData("if (await Permissions.IsAuthorizedAsync(user, AuthorizationPolicies.StudioStaff))", true)]
    [InlineData("_hasHost = await Permissions.IsAuthorizedAsync (user, policy);", true)]
    [InlineData("if (await FacetRoles.IsActiveAsync(user, AppFacet.Host))", false)]
    [InlineData("if (await FacetRoles.HoldsAsync(user, AppFacet.Teacher))", false)]
    public void Detector_FlagsRawMembershipChecksAndNothingElse(string line, bool expected) =>
        Assert.Equal(expected, AsksRawRoleMembership(line));

    // The scan must actually be reading files — an empty enumeration would pass the offender test forever.
    [Fact]
    public void Scan_ReadsARealAndNonEmptySetOfWebSurfaces()
    {
        var webRoot = Path.Combine(FindRepoRoot(), "src", "Web");
        var scanned = WebSources.Enumerate(webRoot, "*.razor", SearchOption.AllDirectories).Count();

        Assert.True(scanned > 50, $"Only {scanned} .razor files found under {webRoot} — the guard is scanning nothing.");
    }

    // The allowlist is only honest if its entries still exist — a renamed or deleted file would otherwise
    // leave a permanent silent hole that the next offender could be dropped into unnoticed.
    [Fact]
    public void Allowlist_HasNoStaleEntries()
    {
        var webRoot = Path.Combine(FindRepoRoot(), "src", "Web");
        var missing = Allowed.Keys
            .Where(a => !File.Exists(Path.Combine(webRoot, a.Replace('/', Path.DirectorySeparatorChar))))
            .ToList();

        Assert.True(
            missing.Count == 0,
            "Allowlisted files no longer exist — delete the entries (an allowlist is a debt register, and a "
                + "stale entry is a hole the next offender falls into unseen):\n" + string.Join("\n", missing));
    }

    private static string Relative(string root, string file) =>
        Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/');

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
