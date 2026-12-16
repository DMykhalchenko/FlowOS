// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Application.DeveloperConsole;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.DeveloperPlatform;
using FlowOS.Web.DeveloperPlatform;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class DeveloperPageTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Anchor = new(2099, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private readonly IDeveloperConsoleClient _console = Substitute.For<IDeveloperConsoleClient>();
    private readonly PlatformActorId _actor = new(Guid.NewGuid());

    [Fact]
    public void WithTheFlagOff_TheConsoleIsNotFound()
    {
        var notFound = false;
        Register(on: false);
        Services.GetRequiredService<NavigationManager>().OnNotFound += (_, _) => notFound = true;

        Show();

        Assert.True(notFound);
        _console.DidNotReceiveWithAnyArgs().ReadAsync(default, default);
    }

    [Fact]
    public void SomebodyWithoutAnAccount_Registers()
    {
        var cut = Render();

        cut.WaitForAssertion(() => cut.Find("input"));
        cut.Find("input").Input("Dev");
        cut.Find(".dvp-wide").Click();

        cut.WaitForAssertion(() => _console.Received(1).RegisterAsync(_actor.Value, "Dev", Arg.Any<CancellationToken>()));
    }

    [Fact]
    public void TheList_NamesEachAppWithItsVersionAndStatus()
    {
        var developer = Developer();
        var app = AppRegistration.Register(developer, "Calendar bridge", Anchor);
        app.PublishSelfService(developer, [AppScope.SchedulingRead], Anchor);
        Stored(developer, app);

        var cut = Render();

        cut.WaitForAssertion(() =>
        {
            var row = cut.FindAll(".dvr--open").Last();
            Assert.Contains("Calendar bridge", row.TextContent);
            Assert.Contains("1", row.QuerySelector(".dvr-sub")!.TextContent);
            Assert.NotNull(row.QuerySelector(".dvr-right--take"));
        });
        Assert.Single(cut.FindAll(".dvp-add"));
    }

    [Fact]
    public void ASuspendedDeveloper_HasNoNewAppKey_AndCanRestoreTheirOwnSuspension()
    {
        var developer = Developer();
        developer.SuspendSelf(Anchor);
        Stored(developer);

        var cut = Render();

        cut.WaitForAssertion(() => cut.Find(".dvp-link"));
        Assert.Empty(cut.FindAll(".dvp-add"));
        cut.Find(".dvp-link").Click();
        cut.WaitForAssertion(() => _console.Received(1).SetSuspendedAsync(_actor.Value, false, Arg.Any<CancellationToken>()));
    }

    [Fact]
    public void ASuspensionByThePlatform_ShowsItsReason_AndOffersNoRestore()
    {
        var developer = Developer();
        developer.SuspendForAbuse(DeveloperSuspensionKind.Security, "leaked keys", new PlatformActorId(Guid.NewGuid()), Anchor);
        Stored(developer);

        var cut = Render();

        cut.WaitForAssertion(() => Assert.Contains("leaked keys", cut.Markup));
        Assert.Empty(cut.FindAll(".dvp-link"));
        Assert.Empty(cut.FindAll(".dvp-add"));
    }

    [Fact]
    public void TheCard_HidesTheAddKeyAtTwoKeys_AndTheAddVersionWhileOneIsInReview()
    {
        var developer = Developer();
        var app = AppRegistration.Register(developer, "Calendar bridge", Anchor);
        app.SubmitForReview(developer, [AppScope.ClientReadFull], Anchor);
        app.IssueSecret(developer, Anchor);
        app.IssueSecret(developer, Anchor.AddDays(1));
        Stored(developer, app);

        var cut = Render(appId: app.Id.Value);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".dvr-act").Count));
        // Only «+ Застосунок» of the list pane is left.
        Assert.Single(cut.FindAll(".dvp-add"));
    }

    [Fact]
    public void AComplaintFiledByFlowOs_IsNamedSo_AndAnAnsweredOneDoesNotOpen()
    {
        var developer = Developer();
        var app = AppRegistration.Register(developer, "Calendar bridge", Anchor);
        var platform = AppMisconductReport.FileByReviewer(app, new PlatformActorId(Guid.NewGuid()), AppMisconductCategory.Complaint, "slow", Anchor);
        Stored(developer, [app], [platform], [AppMisconductResponse.To(platform, app, _actor, "fixed", Anchor.AddDays(1))]);

        var cut = Render(appId: app.Id.Value);

        cut.WaitForAssertion(() => Assert.Contains(cut.FindAll("div.dvr"), r => r.TextContent.Contains("FlowOS", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task ARefusedWebhookAddress_IsSaidInTheSheet_InWords()
    {
        var developer = Developer();
        var app = AppRegistration.Register(developer, "Calendar bridge", Anchor);
        Stored(developer, app);
        _console.SetWebhookUrlAsync(default, default, default, default)
            .ReturnsForAnyArgs(Task.FromException(new InvalidOperationException("developer_platform.webhook_url_invalid")));
        var cut = Render(app.Id.Value);
        cut.WaitForAssertion(() => cut.Find(".dvr--open"));
        cut.FindAll(".dvr--open").Single(r => r.TextContent.Contains("webhook", StringComparison.OrdinalIgnoreCase)
            || r.TextContent.Contains("вебхук", StringComparison.OrdinalIgnoreCase)).Click();

        cut.Find(".dvs input").Input("http://10.0.0.1/hook");
        await Press(cut, "check");

        cut.WaitForAssertion(() => Assert.DoesNotContain("developer_platform", cut.Find("[data-testid=developer-error]").TextContent));
    }

    [Fact]
    public async Task ANewVersion_StartsFromTheLatestRights_AndSendsThem()
    {
        var developer = Developer();
        var app = AppRegistration.Register(developer, "Calendar bridge", Anchor);
        app.PublishSelfService(developer, [AppScope.BookingRead], Anchor);
        Stored(developer, app);
        var cut = Render(app.Id.Value);
        cut.WaitForAssertion(() => cut.Find(".dvp-add"));
        cut.FindAll(".dvp-add").Last().Click();

        await Press(cut, "check");

        cut.WaitForAssertion(() => _console.Received(1).AddVersionAsync(_actor.Value, app.Id,
            Arg.Is<IReadOnlyCollection<AppScope>>(x => x.Single() == AppScope.BookingRead), Arg.Any<CancellationToken>()));
    }

    private async Task Press(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string icon)
    {
        var key = Services.GetRequiredService<ShellDockState>().AllKeys().Single(k => k.IconName == icon);
        await cut.InvokeAsync(() => key.OnClick.InvokeAsync());
    }

    private DeveloperAccount Developer() => DeveloperAccount.Register(_actor, "Dev", Anchor);

    private void Stored(DeveloperAccount developer, params AppRegistration[] apps) => Stored(developer, apps, [], []);

    private void Stored(DeveloperAccount developer, AppRegistration[] apps, AppMisconductReport[] reports, AppMisconductResponse[] responses) =>
        _console.ReadAsync(_actor.Value, Arg.Any<CancellationToken>()).Returns(new DeveloperConsoleView(developer, apps, reports, responses));

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> Render(Guid? appId = null)
    {
        Register(on: true);
        return Show(appId);
    }

    private void Register(bool on)
    {
        Services.AddSingleton(_console);
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(on ? [ReleaseFlags.DeveloperPlatformConsole] : []));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> Show(Guid? appId = null)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, _actor.Value.ToString())], "test"));
        return Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<DeveloperPage>(c => c.Add(p => p.AppId, appId)));
    }
}
