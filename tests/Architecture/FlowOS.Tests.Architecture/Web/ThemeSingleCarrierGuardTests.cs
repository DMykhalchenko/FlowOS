using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// #4129 — the theme had TWO "no explicit choice" defaults, written in two languages: ThemeCookie.cs
// answered flat Light, theme.js answered prefers-color-scheme. Neither was wrong on its own, and a
// disagreement between them was invisible for as long as the public layouts shadowed <html> with
// their own [data-theme] — the shadow hid it on every page where both could be observed at once,
// and dropping the shadow at login is what made it visible, as the theme flipping on sign-in.
//
// Both halves of that shape are guarded here, at source level, because neither is reachable from a
// component render: bUnit does not run theme.js, and the layouts' own render tests passed
// throughout (they asserted the shadow, which was present and working as written).
public sealed class ThemeSingleCarrierGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static string Read(string relative) => File.ReadAllText(Path.Combine(RepoRoot, relative));

    // <html> is the single carrier. Any second element emitting [data-theme] shadows it for its
    // whole subtree, and a shadow that is conditional on anything — auth state, route, layout — is
    // a theme that changes when that condition does.
    [Fact]
    public void OnlyAppRazorEmitsADataThemeAttribute()
    {
        var emitters = Directory
            .EnumerateFiles(Path.Combine(RepoRoot, "src/Web"), "*.razor", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Where(path => Regex.IsMatch(File.ReadAllText(path), @"<[^>]*\sdata-theme="))
            .Select(path => Path.GetFileName(path))
            .OrderBy(name => name)
            .ToList();

        Assert.Equal(["App.razor"], emitters);
    }

    // The server cannot read a media query, so theme.js resolving prefers-color-scheme is the only
    // place the OS preference exists. It reaches first paint solely by being echoed into the cookie
    // ThemeCookie.Resolve reads — an echo written on every load, not only on an explicit toggle.
    // Drop that echo and ThemeCookie's Light fallback silently becomes a second default again.
    [Fact]
    public void ThemeJs_EchoesEveryResolutionIntoTheCookieThemeCookieReads()
    {
        var js = Read("src/Web/FlowOS.Web/wwwroot/js/theme.js");

        var iife = js[js.IndexOf("(function ()", StringComparison.Ordinal)..js.IndexOf("window.flowosTheme", StringComparison.Ordinal)];
        Assert.Contains("prefers-color-scheme: dark", iife);
        Assert.Contains("flowosPersistThemeCookie(theme)", iife);
        Assert.Contains($"'{ThemeCookieName}='", js);
    }

    // Kept as a literal rather than referenced from FlowOS.Web: the point of the assertion above is
    // that the JS and the C# name the SAME cookie, which a shared constant would assume.
    private const string ThemeCookieName = "flowos-theme";

    [Fact]
    public void ThemeCookie_ReadsThatSameCookie()
    {
        var themeCookie = Read("src/Web/FlowOS.Web/ThemeCookie.cs");

        Assert.Contains($"\"{ThemeCookieName}\"", themeCookie);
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
