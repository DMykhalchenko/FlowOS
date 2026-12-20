namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// D32-A1 (DEC-290, #7526) — one door for signing in and for a new account. No link, e-mail or script of the product carries the retired <c>mode=register</c>, and no POST door named
/// <c>/account/register</c> is mapped. The door itself reads the old parameter only to drop it (<c>SignInPage.LegacyMode</c>), by a different spelling this scan does not look for; a new
/// carrier of the old spelling, or a mapped POST, fails here.
/// </summary>
public sealed class NoRegistrationModeOrRegisterEndpointGuardTests
{
    private static readonly string WebRoot = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");

    private static IEnumerable<string> SourceFiles() =>
        WebSources.Enumerate(WebRoot, "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal) || f.EndsWith(".js", StringComparison.Ordinal) || f.EndsWith(".resx", StringComparison.Ordinal))
                && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

    [Fact]
    public void NothingInTheWebLayerCarriesTheRetiredRegistrationMode()
    {
        var carriers = SourceFiles()
            .Where(f => File.ReadAllText(f).Contains("mode=register", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(WebRoot, f).Replace('\\', '/'))
            .ToList();

        Assert.True(carriers.Count == 0, "These files still carry `mode=register` — the door is one, a link goes to /account/sign-in (D32-A1): " + string.Join(", ", carriers));
    }

    [Fact]
    public void NoPostDoorNamedRegisterIsMapped()
    {
        var mapped = SourceFiles()
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) && File.ReadAllText(f).Contains("MapPost(\"/account/register\"", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(WebRoot, f).Replace('\\', '/'))
            .ToList();

        Assert.True(mapped.Count == 0, "A POST /account/register is mapped again (D32-A1, #5236): " + string.Join(", ", mapped));
    }

    // The control: the scan must be able to read a file it is meant to read — the redirect page that lost the parameter still names the door it forwards to.
    [Fact]
    public void TheScan_ReadsTheRedirectPage_AndFindsTheDoorItForwardsTo()
        => Assert.Contains("/account/sign-in", File.ReadAllText(WebSources.Resolve(Path.Combine(WebRoot, "Components", "Pages", "Account", "RegisterPage.razor"))), StringComparison.Ordinal);

    private static string FindRepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Path.GetDirectoryName(dir);

        return dir ?? throw new InvalidOperationException("Repository root (FlowOS.sln) not found above the test output.");
    }
}
