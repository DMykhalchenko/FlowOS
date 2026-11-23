// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.AirAlarm;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Integrations;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #10378 (DEC-409; boards AlarmSource, AlarmSourceDown) — the block «Тривога» of «Інтеграції»: the row «Джерело сигналу», the sheet, the choice that takes effect at once.
public sealed class AlarmSourceSettingsBodyTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Updated = new(2026, 11, 14, 13, 42, 0, TimeSpan.Zero);   // 15:42 in Kyiv
    private static readonly DateTimeOffset DownSince = new(2026, 11, 14, 13, 20, 0, TimeSpan.Zero); // 15:20 in Kyiv
    private static readonly AlarmRegion Kyiv = new("м. Київ", "Київ", "Києва", ["31"]);

    private readonly FakeSpaceAlarmSourceClient _client = new();
    private readonly IReleaseFlagGate _flags = Substitute.For<IReleaseFlagGate>();

    public AlarmSourceSettingsBodyTests()
    {
        Services.AddSingleton<ISpaceAlarmSourceClient>(_client);
        Services.AddSingleton(_flags);
    }

    private static SpaceAlarmSourceView View(AlarmRegion? region = null, SpaceAlarmSourceMode mode = SpaceAlarmSourceMode.Map, AlarmSourceStatus? status = null) =>
        new("Простір Дихання", region ?? Kyiv, region is null ? "вул. Сагайдачного, 12, Київ" : "вул. Сагайдачного, 12", mode, status ?? new AlarmSourceStatus(Updated, null));

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> Render(bool flagOn = true, bool withTenant = true, bool host = true)
    {
        _flags.IsEnabled(ReleaseFlags.IntegrationsAirAlarmSource).Returns(flagOn);
        var claims = new List<Claim> { new(ClaimTypes.Name, "Owner") };
        Services.AddScoped<FlowOS.Web.Security.IClientPermissionCheck>(_ => new StaffOnly(host));
        if (withTenant)
            claims.Add(new Claim("tenant_id", TenantId.New().Value.ToString()));

        return Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(c => c.Value, Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(claims, "test")))))
            .AddChildContent<AlarmSourceSettingsBody>());
    }

    [Fact]
    public void WithTheFlagOff_NothingIsDrawn()
    {
        _client.View = View();

        Assert.Empty(Render(flagOn: false).FindAll("[name=alarm-source-row]"));
    }

    [Fact]
    public void ForAPersonWithNoSpace_NothingIsDrawn()
    {
        _client.View = View();

        Assert.Empty(Render(withTenant: false).FindAll("[name=alarm-source-row]"));
    }

    [Fact]
    public void TheRowSaysTheRegionAndTheWay()
    {
        _client.View = View();

        var row = Render().Find("[name=alarm-source-row]");

        Assert.Contains("Signal source", row.TextContent);
        Assert.Contains("Київ · alarm map", row.TextContent);
    }

    [Fact]
    public void ARegionThatIsNotACityDropsItsPrefixOnly_AnOblastKeepsItsName()
    {
        _client.View = View(new AlarmRegion("Львівська область", "Львівська область", "Львівської області", ["27"]));

        Assert.Contains("Львівська область · alarm map", Render().Find("[name=alarm-source-row]").TextContent);
    }

    [Fact]
    public void ASpaceOnTheMapWithNoRegion_IsByHandInFact_AndTheRowSaysSo()
    {
        _client.View = new SpaceAlarmSourceView("Простір", null, null, SpaceAlarmSourceMode.Map, new AlarmSourceStatus(Updated, null));

        var cut = Render();

        Assert.Equal("by hand only", cut.Find(".asb-line-state").TextContent.Trim());
    }

    [Fact]
    public void ASpaceOnTheHand_ShowsTheRegionAndByHandOnly()
    {
        _client.View = View(mode: SpaceAlarmSourceMode.Manual);

        Assert.Contains("Київ · by hand only", Render().Find("[name=alarm-source-row]").TextContent);
    }

    [Fact]
    public void TheSheet_SaysTheSpaceTheRegionTheAddressAndTheState_AsTheBoardDraws()
    {
        _client.View = View();
        var cut = Render();

        cut.Find("[name=alarm-source-row]").Click();

        var text = cut.Find(".asb-sheet-eyebrow").TextContent + "|" + string.Join("|", cut.FindAll(".asb-row").Select(r => r.TextContent.Trim()));
        Assert.Contains("Простір Дихання · air alarm", text);
        Assert.Contains("м. Київ", text);
        Assert.Contains("by the address: вул. Сагайдачного, 12", text);
        Assert.Equal("working", cut.Find("[data-testid=alarm-source-state] .asb-ok").TextContent.Trim());
        Assert.Contains("updated at 15:42", cut.Find("[data-testid=alarm-source-state]").TextContent);
        Assert.Contains("Data: alerts.in.ua", cut.Find(".asb-data").TextContent);
        Assert.Contains("There are no notifications", cut.Find(".asb-note").TextContent);
    }

    [Fact]
    public void WhenTheSourceIsDown_TheSheetSaysSinceWhenAndThatTheHandStillWorks()
    {
        _client.View = View(status: new AlarmSourceStatus(Updated, DownSince));
        var cut = Render();

        cut.Find("[name=alarm-source-row]").Click();

        Assert.Equal("unavailable since 15:20", cut.Find("[data-testid=alarm-source-state] .asb-bad").TextContent.Trim());
        Assert.Contains("no signal arrives", cut.Find("[data-testid=alarm-source-state]").TextContent);
        Assert.Contains("announced by hand", cut.Find(".asb-note").TextContent);
        Assert.Empty(cut.FindAll("[data-testid=alarm-source-state] .asb-ok"));
    }

    [Fact]
    public void ASourceNeverReadYet_IsNeitherWorkingNorDown()
    {
        _client.View = View(status: new AlarmSourceStatus(null, null));
        var cut = Render();

        cut.Find("[name=alarm-source-row]").Click();

        var state = cut.Find("[data-testid=alarm-source-state]").TextContent;
        Assert.Contains("not checked yet", state);
        Assert.DoesNotContain("working", state);
        Assert.DoesNotContain("unavailable", state);
    }

    [Fact]
    public void TheCurrentChoiceIsTheCheckedRadio()
    {
        _client.View = View(mode: SpaceAlarmSourceMode.Manual);
        var cut = Render();

        cut.Find("[name=alarm-source-row]").Click();

        Assert.Equal("false", cut.Find("[name=alarm-source-map]").GetAttribute("aria-checked"));
        Assert.Equal("true", cut.Find("[name=alarm-source-manual]").GetAttribute("aria-checked"));
    }

    [Fact]
    public void AChoiceTakesEffectAtOnce_WithNoSaveKey_AndTheRowFollows()
    {
        _client.View = View();
        var cut = Render();
        cut.Find("[name=alarm-source-row]").Click();

        cut.Find("[name=alarm-source-manual]").Click();

        Assert.Equal([SpaceAlarmSourceMode.Manual], _client.Chosen);
        cut.WaitForAssertion(() => Assert.Contains("Київ · by hand only", cut.Find("[name=alarm-source-row]").TextContent));
        Assert.Equal("true", cut.Find("[name=alarm-source-manual]").GetAttribute("aria-checked"));
        Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent.Contains("Save", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ASpaceWithNoRegion_CannotChooseTheMap_AndSaysWhy()
    {
        _client.View = new SpaceAlarmSourceView("Простір", null, "вул. Сагайдачного, 12, Мукачево", SpaceAlarmSourceMode.Map, new AlarmSourceStatus(Updated, null));
        var cut = Render();
        cut.Find("[name=alarm-source-row]").Click();

        Assert.True(cut.Find("[name=alarm-source-map]").HasAttribute("disabled"));
        Assert.Contains("The space needs a region", cut.Find("[name=alarm-source-map]").TextContent);
        Assert.Equal("true", cut.Find("[name=alarm-source-manual]").GetAttribute("aria-checked"));
        Assert.Empty(_client.Chosen);
    }

    [Fact]
    public void AFailedSave_SaysSo_AndKeepsTheChoice()
    {
        _client.View = View();
        _client.ThrowOnSet = true;
        var cut = Render();
        cut.Find("[name=alarm-source-row]").Click();

        cut.Find("[name=alarm-source-manual]").Click();

        cut.WaitForAssertion(() => Assert.Contains("could not be saved", cut.Find("[role=alert]").TextContent));
        Assert.Equal("true", cut.Find("[name=alarm-source-map]").GetAttribute("aria-checked"));
    }

    [Fact]
    public void ARefusalOfTheDomain_IsASentenceOnTheSheet_NotAPageThatIsGone()
    {
        _client.View = View();
        _client.RefuseWith = FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Place.PowerOutageQueueInvalid;
        var cut = Render();
        cut.Find("[name=alarm-source-row]").Click();

        cut.Find("[name=alarm-source-manual]").Click();

        cut.WaitForAssertion(() => Assert.Contains("could not be saved", cut.Find("[role=alert]").TextContent));
        Assert.NotEmpty(cut.FindAll("[name=alarm-source-map]"));
    }

    [Fact]
    public void TheSheet_NeverNamesTheReserveSource()
    {
        _client.View = View();
        var cut = Render();
        cut.Find("[name=alarm-source-row]").Click();

        Assert.DoesNotContain("siren", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ukraine alarm", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    private FlowOS.Web.Components.ShellDockState Dock => Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>();

    [Fact]
    public void TheHost_GetsOneRoseKey_AnnounceAnAlarm_OnTheSheet()
    {
        _client.View = View();
        var cut = Render();
        cut.Find("[name=alarm-source-row]").Click();

        var key = Assert.Single(Dock.Current!.Keys!);
        Assert.Equal("Announce an alarm", key.Label);
        Assert.Equal(FlowOS.Web.Components.DockKeyKind.Destructive, key.Kind);
    }

    [Fact]
    public void ANonHost_GetsNoKey()
    {
        _client.View = View();
        var cut = Render(host: false);
        cut.Find("[name=alarm-source-row]").Click();

        Assert.Null(Dock.Current);
    }

    [Fact]
    public void TheKey_AnnouncesAtOnce_AndTurnsIntoTheGreenAllClear_WithTheStateRow()
    {
        _client.View = View();
        var cut = Render();
        cut.Find("[name=alarm-source-row]").Click();

        cut.InvokeAsync(() => Dock.Current!.Keys![0].OnClick.InvokeAsync());

        cut.WaitForAssertion(() =>
        {
            Assert.Equal([true], _client.Announced);
            var key = Assert.Single(Dock.Current!.Keys!);
            Assert.Equal("All clear", key.Label);
            Assert.Equal(FlowOS.Web.Components.DockKeyKind.Primary, key.Kind);
            Assert.True(key.TakeLabel);
            Assert.Contains("alarm by hand since", cut.Find("[data-testid=alarm-source-state]").TextContent);
            Assert.Contains("announced by", cut.Find("[data-testid=alarm-source-state]").TextContent);
        });
    }

    [Fact]
    public void TheAllClear_EndsTheManualAlarm()
    {
        _client.View = View() with { Manual = new ManualAlarmView(Updated, "Олена Коваль") };
        var cut = Render();
        cut.Find("[name=alarm-source-row]").Click();

        cut.InvokeAsync(() => Dock.Current!.Keys![0].OnClick.InvokeAsync());

        cut.WaitForAssertion(() =>
        {
            Assert.Equal([false], _client.Announced);
            Assert.Equal("Announce an alarm", Dock.Current!.Keys![0].Label);
        });
    }

    [Fact]
    public void ASpaceWithNoRegion_ShowsTheTerracottaRegion_AndTheWayToTheAddress()
    {
        _client.View = new SpaceAlarmSourceView("Простір", null, null, SpaceAlarmSourceMode.Map, new AlarmSourceStatus(null, null));
        var cut = Render();
        cut.Find("[name=alarm-source-row]").Click();

        Assert.Contains("asb-bad", cut.Find("[data-testid=alarm-source-no-region]").ClassName);
        Assert.Equal("/settings?active=space-profile", cut.Find("a.asb-link").GetAttribute("href"));
    }

    private sealed class StaffOnly(bool allowed) : FlowOS.Web.Security.IClientPermissionCheck
    {
        public Task<bool> IsAuthorizedAsync(ClaimsPrincipal user, string policyName) => Task.FromResult(allowed);
    }
}
