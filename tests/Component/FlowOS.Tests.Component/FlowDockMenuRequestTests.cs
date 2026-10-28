using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Web.Components.Layout;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #8935 — the header avatar asks the «Меню» sheet for the person alone through `?menu=me`. That request is the avatar's, not the dock key's.
public sealed class FlowDockMenuRequestTests : FlowOSTestContext
{
    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderShell()
    {
        JSInterop.Setup<string>("flowosTheme.get").SetResult("light");
        foreach (var module in new[] { "sheet-swipe", "sheet-focus" })
            JSInterop.SetupModule($"./js/{module}.js?v={FlowOS.Web.AssetVersion.Current}").Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.ShellDesktopRail, ReleaseFlags.ShellMenuBoard));

        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "Student"), new Claim("tenant_id", Guid.NewGuid().ToString())], "test"));
        return Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(c => c.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<MainLayout>(l => l.Add(c => c.Body, (RenderFragment)(b => b.AddContent(0, "Page body")))));
    }

    private static string Sheets(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> shell) =>
        $"sheets={shell.FindAll(".dp").Count} personOnly={shell.FindAll(".dp--me").Count}";

    private NavigationManager Nav => Services.GetRequiredService<NavigationManager>();

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> ShellAfterTheAvatarsRequest()
    {
        var shell = RenderShell();
        Nav.NavigateTo("/me/feed?menu=me");
        shell.WaitForState(() => shell.FindAll(".dp").Count > 0);
        return shell;
    }

    [Fact]
    public void TheAvatarsRequest_OpensOneSheet_WithThePersonAlone()
    {
        var shell = ShellAfterTheAvatarsRequest();

        Assert.Single(shell.FindAll(".dp"));
        Assert.Single(shell.FindAll(".dp--me"));
    }

    // The bug: the dock's own key opened a SECOND sheet, and it asked for the person again because the address still carried the avatar's request.
    [Fact]
    public void TheDocksMenuKey_WhileTheAvatarsSheetIsUp_LeavesOneSheet_ThePlaces_AndTakesTheRequestOffTheAddress()
    {
        var shell = ShellAfterTheAvatarsRequest();

        shell.Find(".dk-key--menu").Click();

        Assert.Single(shell.FindAll(".dp"));
        Assert.Empty(shell.FindAll(".dp--me"));
        Assert.DoesNotContain("menu=", Nav.Uri);
    }

    [Fact]
    public void ClosingTheAvatarsSheet_TakesTheRequestOffTheAddress_SoTheDocksKeyOpensThePlaces()
    {
        var shell = ShellAfterTheAvatarsRequest();

        shell.Find(".ls-scrim--menu").Click();
        Assert.Empty(shell.FindAll(".dp"));
        Assert.DoesNotContain("menu=", Nav.Uri);

        shell.Find(".dk-key--menu").Click();

        Assert.Single(shell.FindAll(".dp"));
        Assert.Empty(shell.FindAll(".dp--me"));
    }

    [Fact]
    public void TheRailsMenuKey_AfterTheAvatarsSheetWasClosed_OpensThePlaces_NotThePersonAgain()
    {
        var shell = ShellAfterTheAvatarsRequest();
        shell.Find(".ls-scrim--menu").Click();

        shell.Find(".frl-key--menu").Click();

        Assert.Single(shell.FindAll(".dp"));
        Assert.Empty(shell.FindAll(".dp--me"));
    }

    [Fact]
    public void ADockKeyPressedWithNoRequestAnywhere_StillOpensThePlaces_AndLeavesTheAddressAlone()
    {
        var shell = RenderShell();
        Nav.NavigateTo("/me/feed?tab=x");

        shell.Find(".dk-key--menu").Click();

        Assert.Single(shell.FindAll(".dp"));
        Assert.Empty(shell.FindAll(".dp--me"));
        Assert.EndsWith("/me/feed?tab=x", Nav.Uri);
    }

    // The guard that keeps the dock's sheet open across the location change its own key causes must not outlive that sheet: closed, the next navigation is an
    // ordinary one, and an ordinary navigation closes a menu.
    [Fact]
    public void TheDocksSheet_ClosedByItsKey_DoesNotSwallowTheNextNavigation()
    {
        var shell = ShellAfterTheAvatarsRequest();
        shell.Find(".dk-key--menu").Click();
        Assert.Single(shell.FindAll(".dp"));

        shell.Find(".dk-key--menu").Click();
        Assert.Empty(shell.FindAll(".dp"));

        shell.Find(".dk-key--menu").Click();
        Assert.Single(shell.FindAll(".dp"));
        Nav.NavigateTo("/calendar");

        Assert.Empty(shell.FindAll(".dp"));
    }
}
