using Xunit;

namespace FlowOS.Tests.Component;

// #2655 — the landing page's primary CTAs linked to /account/register, whose ONLY job is an
// OnInitialized-time Nav.NavigateTo redirect to /account/sign-in?mode=register. On a page with no
// interactive circuit yet, that redirect is a real HTTP-level round trip — a genuine full-page
// reload, not a Blazor transition — hit on literally every "Get Started"/"Create Your Practice"
// click. Fixed by pointing the landing CTAs straight at the destination; /account/register itself
// stays as a compat redirect for external links/bookmarks, so it must never gain a real caller again.
public sealed class HomePageAuthLinksTests
{
    [Fact]
    public void LandingCtas_LinkDirectlyToSignIn_NotThroughTheRegisterRedirect()
    {
        var source = ReadSource();
        Assert.DoesNotContain("href=\"/account/register\"", source);
    }

    private static string ReadSource()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!,
            "src", "Web", "FlowOS.Web", "Components", "Pages", "Home.razor"));
    }
}
