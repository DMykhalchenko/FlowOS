using System.Security.Claims;
using FlowOS.Web.Components.Layout;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

public sealed class MainLayoutTests : FlowOSTestContext
{
    public MainLayoutTests()
    {
        JSInterop.Setup<string>("flowosTheme.get").SetResult("light");
    }

    [Fact]
    public void Shell_Renders_Body_And_Chrome_For_Authenticated_User()
    {
        // This test verifies the shell scaffolding renders body content and key structural chrome.
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Studio admin"),
            new Claim("tenant_id", Guid.NewGuid().ToString())
        ], "test"));

        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<MainLayout>(layout => layout
                .Add(p => p.Body, (RenderFragment)(builder => builder.AddContent(0, "Page body")))));

        Assert.Contains("Page body", cut.Markup);
        Assert.Contains("flow-shell", cut.Markup);
        Assert.Contains("dock-wrap", cut.Markup);
    }

    // Owner 2026-10-21 (21d §3, 21f §4, 21i §2; boards NavPhoneHost, NavPhoneStudent, NavRules): the header holds the wordmark, the bell and the avatar (and, since DEC-389, the envelope). No role chip (the role is a category of
    // the filter) and no search lens (so is the search). The positive half is in the same test: the four are found, so «nothing else» means something.
    // DEC-389 (#9140): the envelope «Повідомлення» joined the bell «Події» (the page «Вхідні» is gone), so the header holds FOUR things.
    [Fact]
    public void Header_HoldsTheWordmark_TheEnvelope_TheBell_AndTheAvatar_AndNothingElse()
    {
        var cut = RenderShell();
        var header = cut.Find("header.flow-header");

        Assert.NotNull(header.QuerySelector("a.flow-brand"));          // the wordmark
        Assert.NotNull(header.QuerySelector("a.flow-hact[href='/me/messages']"));       // the envelope
        Assert.NotNull(header.QuerySelector("a.flow-hact[href='/me/notifications']"));  // the bell
        Assert.NotNull(header.QuerySelector("a.fam-trigger"));         // the avatar
        Assert.Empty(header.QuerySelectorAll("button, input, form"));  // no chip, no lens, no switch of any kind
        Assert.Equal(4, header.QuerySelectorAll("a").Length);
    }

    // page-canon §1 (#2609): the top-bar right cluster is bell + one account trigger now — language/theme/sign-out/
    // settings are no longer standalone header icons. Since D46-N2 (#7655) that trigger is a link to «Акаунт».
    [Fact]
    public void Header_Renders_Bell_And_AccountMenu_Only()
    {
        var cut = RenderShell();

        Assert.NotNull(cut.Find("a.flow-hact")); // the bell
        Assert.Equal("/me/feed?menu=me", cut.Find("a.fam-trigger").GetAttribute("href")); // FlowAccountMenu's avatar link
        Assert.Empty(cut.FindAll("form.flow-lang-switch"));
        Assert.Empty(cut.FindAll("button.flow-theme-switch"));
        Assert.Empty(cut.FindAll("form.flow-logout-form"));
    }

    // D41-K-F5 / #7613 — the first Tab on an app page is «Перейти до вмісту», and it lands on the <main> landmark.
    [Fact]
    public void SkipLink_IsTheFirstFocusableElement_OfTheShell()
    {
        var cut = RenderShell();

        var first = cut.Find(".flow-shell").QuerySelectorAll("a[href], button").First();

        Assert.Contains("flow-skip", first.ClassName);
        Assert.False(string.IsNullOrWhiteSpace(first.TextContent));
    }

    [Fact]
    public void SkipLink_TargetsTheMainLandmark_WhichCanTakeProgrammaticFocus()
    {
        var cut = RenderShell();

        var link = cut.Find("a.flow-skip");
        var main = cut.Find("main.flow-content");

        Assert.EndsWith("#" + main.Id, link.GetAttribute("href"));
        Assert.Equal("flow-main", main.Id);
        Assert.Equal("-1", main.GetAttribute("tabindex"));
    }

    [Fact]
    public void Brand_Logo_Points_To_Calendar_Home_Route()
    {
        var cut = RenderShell();

        var brand = cut.Find("a.flow-brand");

        Assert.Equal("/calendar", brand.GetAttribute("href"));
    }

    // #6368 — «Меню» replaced «Робочий простір»: it is a button that raises the launcher sheet, so no
    // route lights it. On the calendar the calendar key is the lit one and «Меню» stays quiet.
    [Fact]
    public void DockNav_Calendar_Item_Is_Active_On_Calendar_Route_And_Menu_Is_Not()
    {
        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("calendar");

        var cut = RenderShell();

        var calendar = cut.FindAll("a.dk-key").Single(a => a.GetAttribute("href") == "/calendar");
        Assert.Contains("is-on", calendar.GetAttribute("class") ?? string.Empty);
        Assert.Equal("page", calendar.GetAttribute("aria-current"));
        var menu = cut.Find("button.dk-key--menu");
        Assert.DoesNotContain("is-on", menu.GetAttribute("class") ?? string.Empty);
        Assert.Null(menu.GetAttribute("aria-current"));
    }

    // #6944 — «Актуальне» is a dock key again (it was a launcher tile from #6368): standing on the bare feed
    // lights it, and only it.
    [Fact]
    public void DockNav_Actual_Is_Lit_On_The_Feed()
    {
        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("me/feed");

        var cut = RenderShell();

        var lit = Assert.Single(cut.FindAll(".dk-key.is-on"));
        Assert.Equal("/me/feed", lit.GetAttribute("href"));
    }

    // `?group=<id>` is a tile the launcher sheet opened — another destination: «Актуальне» goes quiet and «Меню» is the lit key (D52-K17, #8305).
    [Fact]
    public void DockNav_Only_Menu_Is_Active_On_Another_Feed_Cell()
    {
        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("me/feed?group=discover");

        var cut = RenderShell();

        var lit = Assert.Single(cut.FindAll(".dk-key.is-on"));
        Assert.Contains("dk-key--menu", lit.GetAttribute("class") ?? string.Empty);
        Assert.Equal("page", lit.GetAttribute("aria-current"));
    }

    [Fact]
    public void DockNav_Renders_Three_Items_For_Authenticated_User()
    {
        var cut = RenderShell();

        var dock = cut.Find("nav.dock-wrap");
        Assert.NotNull(dock);

        // Two links (Актуальне, Календар) and one button («Меню», #6368), then the fourth slot, in the DOM but taking no cell without actions (D52-K20).
        Assert.Equal(3, cut.FindAll(".dk-key:not(.dk-key--actions)").Count);
        Assert.Equal(2, cut.FindAll("a.dk-key").Count);
        Assert.Single(cut.FindAll(".dk-wrap--idle"));
    }

    // #12190 — a person with no name yet gets the first letter of a CONFIRMED address; an e-mail claim never confirmed gives «?», not its letter.
    [Theory]
    [InlineData(true, "Z")]
    [InlineData(false, "?")]
    public void TheAvatarLetter_OfAPersonWithNoName_ComesFromAConfirmedAddressOnly(bool confirmed, string expected)
    {
        var actor = Guid.NewGuid();
        var identities = NSubstitute.Substitute.For<FlowOS.Web.Account.IAccountIdentityReader>();
        NSubstitute.SubstituteExtensions.Returns(
            identities.ReadAsync(new FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId(actor), NSubstitute.Arg.Any<CancellationToken>()),
            new FlowOS.Web.Account.AccountIdentity(FlowOS.Modules.Platform.Domain.Identity.AccountKeyKind.Telegram, null, confirmed ? "zoe@example.com" : null, null));
        Services.AddSingleton(identities);
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "tg-7700012190"),
            new Claim(ClaimTypes.Email, "zoe@example.com"),
            new Claim(FlowOS.Web.Components.FlowClaimTypes.PlatformActorId, actor.ToString()),
        ], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<MainLayout>(layout => layout
                .Add(p => p.Body, (RenderFragment)(builder => builder.AddContent(0, "Page body")))));

        cut.WaitForAssertion(() => Assert.Equal(expected, cut.Find(".fam-initial").TextContent.Trim()));
    }

    // #13722 — the layout reads the face once; the signal of a change made on this circuit makes it read again.
    [Fact]
    public void TheRailShowsTheNewPhoto_WhenThePersonChangesIt()
    {
        var actor = Guid.NewGuid();
        var faces = new Dictionary<Guid, string> { [actor] = "ref-old" };
        Services.AddSingleton<FlowOS.Web.Profile.IPersonAvatarClient>(new FakePersonAvatarClient(faces));
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "Studio admin"), new Claim(FlowOS.Web.Components.FlowClaimTypes.PlatformActorId, actor.ToString())], "test"));
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<MainLayout>(layout => layout
                .Add(p => p.Body, (RenderFragment)(builder => builder.AddContent(0, "Page body")))));
        cut.WaitForAssertion(() => Assert.Contains("/media/ref-old", cut.FindAll("img.fam-photo").Select(i => i.GetAttribute("src"))));

        faces[actor] = "ref-new";
        Services.GetRequiredService<FlowOS.Web.Shell.ShellAccountSignal>().Raise();

        cut.WaitForAssertion(() => Assert.All(cut.FindAll("img.fam-photo"), img => Assert.Equal("/media/ref-new", img.GetAttribute("src"))));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderShell()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Studio admin"),
            new Claim("tenant_id", Guid.NewGuid().ToString())
        ], "test"));

        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<MainLayout>(layout => layout
                .Add(p => p.Body, (RenderFragment)(builder => builder.AddContent(0, "Page body")))));
    }
}
