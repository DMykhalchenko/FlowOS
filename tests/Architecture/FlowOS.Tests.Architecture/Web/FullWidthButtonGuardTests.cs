using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Ratchet guard for component-canon §3/§4: <b>full-width single-action buttons are forbidden</b>
/// — including the one-action "do X" bar a mockup might show (the canon overrides the mockup).
/// A surface resolves its actions one of two canon ways instead: (a) group them onto a FlowPlate
/// whose key invokes a menu (the dock / calendar-day pattern), or (b) show the one primary action
/// inline and defer the rest to a bottom-sheet opened from a «Деталі» / overflow key (the feed-item
/// pattern). A confirm button living <i>inside</i> a bottom-sheet is form (b) and is fine.
///
/// Detection proxy: a component-CSS rule whose selector names a <c>*-btn</c>/<c>*-cta</c> class and
/// whose body sets <c>width: 100%</c>. A live scan (2026-06-27) found the entries in
/// <see cref="KnownFullWidth"/> — mostly auth/onboarding pages and one in-sheet confirm. They are
/// grandfathered so the build stays green, but the set is a ratchet: any NEW full-width button fails
/// this test. The baseline must only ever shrink — migrate each page-level CTA to a FlowPlate menu or
/// a «Деталі» sheet and delete its entry. See docs/ui/component-canon.md §4.
/// </summary>
public sealed class FullWidthButtonGuardTests
{
    private static readonly string ComponentsRoot =
        Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components");

    // A button/cta class token anywhere in a selector.
    private static readonly Regex ButtonClass =
        new(@"\.([A-Za-z0-9_-]*(?:btn|cta)[A-Za-z0-9_-]*)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex FullWidth =
        new(@"width\s*:\s*100%", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // Grandfathered full-width buttons (2026-06-27 scan). Ratchet: this set may only shrink.
    // Each is a page-level CTA to migrate to a FlowPlate menu / «Деталі» sheet — except
    // .ev-cancel-btn, which already lives inside the cancel bottom-sheet (canon form b).
    private static readonly HashSet<string> KnownFullWidth = new(StringComparer.Ordinal)
    {
        ".bk-confirm-btn :: src/Web/FlowOS.Web/Components/Pages/Public/BookingPage.razor.css",
        ".ev-cancel-btn :: src/Web/FlowOS.Web/Components/Pages/Student/EventDetailPage.razor.css",
        ".forgot-btn :: src/Web/FlowOS.Web/Components/Pages/Account/ForgotPasswordPage.razor.css",
        ".ml-remove-btn :: src/Web/FlowOS.Web/Components/Pages/Practitioner/MediaLibraryPage.razor.css",
        ".ob-btn :: src/Web/FlowOS.Web/Components/Pages/Onboarding/HostOnboardingPage.razor.css",
        ".ob-btn :: src/Web/FlowOS.Web/Components/Pages/Onboarding/StudentOnboardingPage.razor.css",
        ".ob-btn :: src/Web/FlowOS.Web/Components/Pages/Onboarding/TeacherOnboardingPage.razor.css",
        ".pp-btn--full :: src/Web/FlowOS.Web/Components/Pages/Practitioner/ProfilePage.razor.css",
        ".register-btn :: src/Web/FlowOS.Web/Components/Pages/Account/RegisterPage.razor.css",
        ".reset-btn :: src/Web/FlowOS.Web/Components/Pages/Account/ResetPasswordPage.razor.css",
        ".signout-btn :: src/Web/FlowOS.Web/Components/Pages/Account/SignOutPage.razor.css",
    };

    [Fact]
    public void ComponentCss_HasNoNewFullWidthSingleActionButtons()
    {
        var newOffenders = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var file in Directory.EnumerateFiles(ComponentsRoot, "*.razor.css", SearchOption.AllDirectories))
        {
            if (IsBuildArtifact(file)) continue;
            var rel = ToRelative(file);

            // Split on '}' → one rule per chunk; the last '{' separates selector from body
            // (handles a rule nested inside an @media wrapper too).
            foreach (var chunk in File.ReadAllText(file).Split('}'))
            {
                var brace = chunk.LastIndexOf('{');
                if (brace < 0) continue;
                var selector = chunk[..brace];
                var body = chunk[(brace + 1)..];
                if (!FullWidth.IsMatch(body)) continue;

                var classes = ButtonClass.Matches(selector);
                if (classes.Count == 0) continue;
                var cls = "." + classes[^1].Groups[1].Value;

                var key = $"{cls} :: {rel}";
                if (!KnownFullWidth.Contains(key))
                    newOffenders.Add(key);
            }
        }

        Assert.True(
            newOffenders.Count == 0,
            "New full-width single-action button(s) (component-canon §4: forbidden — including a "
            + "mockup's one-action bar). Resolve actions as a FlowPlate menu (dock-style) or a primary "
            + "action + «Деталі» bottom-sheet; a confirm button inside a sheet is fine. Offenders:"
            + $"{Environment.NewLine}{string.Join(Environment.NewLine, newOffenders)}");
    }

    private static bool IsBuildArtifact(string path) =>
        path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
        || path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}");

    private static string ToRelative(string path) =>
        Path.GetRelativePath(FindRepoRoot(), path).Replace('\\', '/');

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
