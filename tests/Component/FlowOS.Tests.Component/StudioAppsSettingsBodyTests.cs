using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.DeveloperPlatform.Application.StudioApps;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.DeveloperPlatform;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #13020 — «Застосунки» of a space: the list, the card of one app, revoking and reporting (boards SpaceApps, SpaceAppsEmpty, SpaceApp, SpaceAppReported, SpaceAppRevoke, SpaceAppReport).
public sealed class StudioAppsSettingsBodyTests : FlowOSTestContext
{
    private readonly IStudioAppsClient _client = Substitute.For<IStudioAppsClient>();
    private readonly TenantId _space = TenantId.New();
    private readonly PlatformActorId _viewer = new(Guid.NewGuid());
    private readonly AppInstallationId _schedule = new(Guid.NewGuid());
    private readonly AppInstallationId _attendance = new(Guid.NewGuid());
    private static readonly DateTimeOffset Installed = new(2026, 12, 12, 0, 0, 0, TimeSpan.Zero);

    public StudioAppsSettingsBodyTests()
    {
        Services.AddSingleton(_client);
        foreach (var module in new[] { "sheet-swipe", "sheet-focus" })
            JSInterop.SetupModule($"./js/{module}.js?v={FlowOS.Web.AssetVersion.Current}").Mode = Bunit.JSRuntimeMode.Loose;
        _client.SpaceNameAsync(_space, Arg.Any<CancellationToken>()).Returns("Простір Дихання");
    }

    private void Installs(params StudioAppRow[] rows) =>
        _client.ListAsync(_viewer, _space, Arg.Any<CancellationToken>()).Returns(rows);

    private void Card(AppInstallationId id, string name, int failed = 0, DateTimeOffset? reportedAt = null) =>
        _client.ReadAsync(_viewer, _space, id, Arg.Any<CancellationToken>()).Returns(new StudioAppDetail(
            id, name, "Студія Код", Installed, [AppScope.SchedulingRead, AppScope.ClientReadBasic],
            [.. Enumerable.Range(0, failed).Select(i => new StudioFailedDelivery("BookingCreated", Installed.AddDays(2 + i)))], reportedAt));

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderBody(AppInstallationId? open = null)
    {
        if (open is { } id)
            Services.GetRequiredService<NavigationManager>().NavigateTo($"/admin/apps?app={id.Value}");

        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "Host"), new Claim("platform_actor_id", _viewer.Value.ToString())], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));
        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<StudioAppsSettingsBody>(body => body.Add(b => b.Tenant, _space)));
    }

    [Fact]
    public void TheList_ShowsEachApp_AndOnlyTheOnesWithFailuresCarryACount()
    {
        Installs(new StudioAppRow(_schedule, "Розклад на сайті", "Студія Код", Installed, 2), new StudioAppRow(_attendance, "Облік відвідувань", "Студія Код", Installed, 0));

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Contains("Розклад на сайті", cut.Markup));
        Assert.Equal(2, cut.FindAll("a[name=studio-app-open]").Count);
        Assert.Single(cut.FindAll(".sapps-failed"));
        Assert.Contains("2", cut.Find(".sapps-failed").TextContent);
        Assert.DoesNotContain("Settings.Apps.", cut.Markup);
    }

    [Fact]
    public void ASpaceWithNoApps_SaysSo_AndDrawsNoList()
    {
        Installs();

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sapps-empty")));
        Assert.Empty(cut.FindAll("a[name=studio-app-open]"));
    }

    [Fact]
    public void TheCard_ListsWhatWasAllowed_TheFailedEvents_AndBothLinks()
    {
        Installs(new StudioAppRow(_schedule, "Розклад на сайті", "Студія Код", Installed, 2));
        Card(_schedule, "Розклад на сайті", failed: 2);
        var cut = RenderBody(_schedule);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".sas-can").Count));
        Assert.Equal(2, cut.FindAll(".sas-fail").Count);
        Assert.NotEmpty(cut.FindAll("button.sas-report-open"));
        Assert.NotEmpty(cut.FindAll("button.sas-revoke-open"));
    }

    [Fact]
    public void AReportedApp_ShowsTheReportLine_AndNoLongerOffersTheReportLink()
    {
        Installs(new StudioAppRow(_schedule, "Розклад на сайті", "Студія Код", Installed, 0));
        Card(_schedule, "Розклад на сайті", reportedAt: Installed.AddDays(4));
        var cut = RenderBody(_schedule);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sas-fail")));
        Assert.Empty(cut.FindAll("button.sas-report-open"));
        Assert.NotEmpty(cut.FindAll("button.sas-revoke-open"));
    }

    [Fact]
    public void Revoking_AsksOnce_NamesTheSpace_AndOnlyTheKeyActs()
    {
        Installs(new StudioAppRow(_schedule, "Розклад на сайті", "Студія Код", Installed, 0));
        Card(_schedule, "Розклад на сайті");
        _client.RevokeAsync(_viewer, _space, _schedule, Arg.Any<CancellationToken>()).Returns(true);
        var cut = RenderBody(_schedule);

        cut.WaitForAssertion(() => cut.Find("button.sas-revoke-open").Click());

        cut.WaitForAssertion(() => Assert.Contains("Простір Дихання", cut.Find(".sas-sub").TextContent));
        _client.DidNotReceive().RevokeAsync(Arg.Any<PlatformActorId>(), Arg.Any<TenantId>(), Arg.Any<AppInstallationId>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void OpeningAnotherApp_WhileTheRevokeQuestionIsOpen_StartsFromItsCard_AndNothingIsRevoked()
    {
        Installs(
            new StudioAppRow(_schedule, "Розклад на сайті", "Студія Код", Installed, 0),
            new StudioAppRow(_attendance, "Облік відвідувань", "Студія Код", Installed, 0));
        Card(_schedule, "Розклад на сайті");
        Card(_attendance, "Облік відвідувань");
        var cut = RenderBody(_schedule);
        cut.WaitForAssertion(() => cut.Find("button.sas-revoke-open").Click());
        cut.WaitForAssertion(() => Assert.Contains("Простір Дихання", cut.Find(".sas-sub").TextContent));

        Services.GetRequiredService<NavigationManager>().NavigateTo($"/admin/apps?app={_attendance.Value}");

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Облік відвідувань", cut.Find(".sas-title").TextContent);
            Assert.NotEmpty(cut.FindAll("button.sas-revoke-open"));
        });
        _client.DidNotReceive().RevokeAsync(Arg.Any<PlatformActorId>(), Arg.Any<TenantId>(), Arg.Any<AppInstallationId>(), Arg.Any<CancellationToken>());
    }

    // #14082 — a row opens the card: the focus goes into it, so Esc is heard. A card that arrives with the page keeps it on the heading.
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public void ACardOpenedFromTheList_TakesTheFocus_AndOneThatArrivedWithThePageDoesNot(bool arrivedOpen, int moves)
    {
        var focus = JSInterop.SetupModule($"./js/panel-focus.js?v={FlowOS.Web.AssetVersion.Current}");
        focus.SetupVoid("open", _ => true).SetVoidResult();
        focus.SetupVoid("close", _ => true).SetVoidResult();
        Installs(new StudioAppRow(_attendance, "Облік відвідувань", "Студія Код", Installed, 0));
        Card(_attendance, "Облік відвідувань");
        var cut = RenderBody(arrivedOpen ? _attendance : null);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("a[name=studio-app-open]")));
        if (!arrivedOpen)
            Services.GetRequiredService<NavigationManager>().NavigateTo($"/admin/apps?app={_attendance.Value}");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sas-title")));
        Assert.Equal(moves, focus.Invocations["open"].Count);
    }
}
