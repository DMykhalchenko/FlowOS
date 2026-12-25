// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Web.Components.Pages.Platform.Apps;
using FlowOS.Web.Platform;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>/platform/apps (#13021): the flag, the role on the read and on the act, and the reason every act asks for (DEC-306).</summary>
public sealed class PlatformAppsPageTests : FlowOSTestContext
{
    private static readonly Guid Operator = Guid.NewGuid();
    private static readonly DateTimeOffset Registered = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);

    private readonly IPlatformAppsAdminClient _client = Substitute.For<IPlatformAppsAdminClient>();
    private readonly IPlatformAdminGate _gate = Substitute.For<IPlatformAdminGate>();
    private readonly OperatorDeveloperRow _olena = new(Guid.NewGuid(), "Олена Коваль", Registered, false, null, [new(Guid.NewGuid(), "Нагадувач", false)]);
    private readonly OperatorDeveloperRow _taras = new(
        Guid.NewGuid(), "Тарас Мельник", Registered, false, new(OperatorSuspensionKind.Security, "ключ відкритий", Registered), []);

    public PlatformAppsPageTests()
    {
        Services.AddSingleton(_client);
        Services.AddSingleton(_gate);
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.DeveloperPlatformOperator));
        JSInterop.SetupVoid("Blazor._internal.domWrapper.focus", _ => true).SetVoidResult();
        _gate.IsPlatformAdminAsync(Arg.Any<Task<AuthenticationState>?>()).Returns(true);
        _client.ListDevelopersAsync(Arg.Any<CancellationToken>()).Returns([_olena, _taras]);
        _client.ListPendingVersionsAsync(Arg.Any<CancellationToken>()).Returns([_journal]);
        _client.ListReportsAsync(Arg.Any<CancellationToken>()).Returns([_complaint]);
    }

    private readonly OperatorVersionRow _journal = new(
        Guid.NewGuid(), "Журнал залу", true, 2, Registered, ["SchedulingRead", "ClientReadFull"], ["ClientReadFull"],
        "https://example.com/hook", null, "Марія Бондар", Registered, null);

    private readonly OperatorReportRow _complaint = new(
        Guid.NewGuid(), Guid.NewGuid(), "Нагадувач", "Олена Коваль", false, "листи без запиту", "Простір Дихання", Registered, null, null);

    private IRenderedComponent<PlatformAppsPage> RenderReport(OperatorReportRow report)
    {
        _client.ListReportsAsync(Arg.Any<CancellationToken>()).Returns([report]);
        var cut = RenderPage();
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/platform/apps?t=reports&r={report.Id}");
        return cut;
    }

    private IRenderedComponent<PlatformAppsPage> RenderPage()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Operator.ToString())], "test"));
        return Render<PlatformAppsPage>(p => p.AddCascadingValue(Task.FromResult(new AuthenticationState(user))));
    }

    private IRenderedComponent<PlatformAppsPage> RenderDevelopers()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("/platform/apps?t=developers");
        return RenderPage();
    }

    private IRenderedComponent<PlatformAppsPage> RenderVersion()
    {
        var cut = RenderPage();
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/platform/apps?a={_journal.AppId}");
        return cut;
    }

    private void Pick(OperatorDeveloperRow row) =>
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/platform/apps?t=developers&d={row.Id}");

    [Fact]
    public void WithTheFlagOff_NothingIsRead()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OffReleaseFlagGate());

        var cut = RenderPage();

        Assert.Empty(cut.FindAll("a.pap-row"));
        _client.DidNotReceive().ListDevelopersAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public void WithoutTheOperatorRole_TheListIsNeverRead()
    {
        _gate.IsPlatformAdminAsync(Arg.Any<Task<AuthenticationState>?>()).Returns(false);

        var cut = RenderPage();

        Assert.Contains("pap-state", cut.Markup);
        Assert.Empty(cut.FindAll("a.pap-row"));
        _client.DidNotReceive().ListDevelopersAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ARoleTakenAwayWhileThePageIsOpen_StopsTheAct()
    {
        var cut = RenderDevelopers();
        Pick(_olena);
        cut.Find("button.pap-verify").Click();
        cut.Find("textarea").Change("перевірили");
        _gate.IsPlatformAdminAsync(Arg.Any<Task<AuthenticationState>?>()).Returns(false);

        cut.Find("button.pap-confirm").Click();

        _client.DidNotReceive().VerifyDeveloperAsync(Arg.Any<OperatorContext>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        Assert.Empty(cut.FindAll("a.pap-row"));
    }

    [Fact]
    public void Verify_AsksForAReason_ThenActsAsTheSignedInOperator()
    {
        var cut = RenderDevelopers();
        Pick(_olena);
        cut.Find("button.pap-verify").Click();

        cut.Find("button.pap-confirm").Click();
        _client.DidNotReceive().VerifyDeveloperAsync(Arg.Any<OperatorContext>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        Assert.Equal("true", cut.Find("textarea").GetAttribute("aria-invalid"));

        cut.Find("textarea").Change("перевірили сайт");
        cut.Find("button.pap-confirm").Click();

        _client.Received(1).VerifyDeveloperAsync(
            Arg.Is<OperatorContext>(o => o.Actor.Value == Operator), _olena.Id, "перевірили сайт", Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Suspend_SendsTheChosenKind()
    {
        var cut = RenderDevelopers();
        Pick(_olena);
        cut.Find("button.pap-suspend").Click();
        cut.FindAll(".pap-kinds input")[1].Change(true);
        cut.Find("textarea").Change("скарги");

        cut.Find("button.pap-confirm").Click();

        _client.Received(1).SuspendDeveloperAsync(
            Arg.Any<OperatorContext>(), _olena.Id, OperatorSuspensionKind.Complaint, "скарги", Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ASuspendedDeveloper_IsOfferedReinstateOnly_AndARefusalStaysOnTheCard()
    {
        _client.ReinstateDeveloperAsync(Arg.Any<OperatorContext>(), _taras.Id, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns("developer_platform.reinstatement_needs_developer");
        var cut = RenderDevelopers();
        Pick(_taras);

        Assert.Single(cut.FindAll(".plc-actions button")).Click();
        cut.Find("textarea").Change("виправлено");
        cut.Find("button.pap-confirm").Click();

        Assert.NotEmpty(cut.FindAll(".plc [role=alert].flow-inline-message-error"));
    }

    [Fact]
    public void TheSearch_MatchesAnAppName()
    {
        var cut = RenderDevelopers();

        cut.Find(".pap-search input").Change("нагад");

        Assert.Contains("Олена Коваль", Assert.Single(cut.FindAll("a.pap-row")).TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void TheQueueOfVersions_IsTheFirstTab_AndItsCardSaysWhatIsNew()
    {
        var cut = RenderVersion();

        Assert.Single(cut.FindAll("a.pap-row"));
        Assert.Contains("Full student profile", cut.Find(".pap-new").TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("button.pap-approve", true)]
    [InlineData("button.pap-reject", false)]
    public void ADecisionOnAVersion_AsksForAReason_ThenActs(string key, bool approve)
    {
        var cut = RenderVersion();
        cut.Find(key).Click();

        cut.Find("button.pap-confirm").Click();
        Assert.Equal("true", cut.Find("textarea").GetAttribute("aria-invalid"));
        cut.Find("textarea").Change("причина");
        cut.Find("button.pap-confirm").Click();

        if (approve)
            _client.Received(1).ApproveVersionAsync(Arg.Any<OperatorContext>(), _journal.AppId, 2, "причина", Arg.Any<CancellationToken>());
        else
            _client.Received(1).RejectVersionAsync(Arg.Any<OperatorContext>(), _journal.AppId, 2, "причина", Arg.Any<CancellationToken>());
    }

    [Fact]
    public void WithoutTheOperatorRole_TheQueueIsNeverRead()
    {
        _gate.IsPlatformAdminAsync(Arg.Any<Task<AuthenticationState>?>()).Returns(false);

        RenderVersion();

        _client.DidNotReceive().ListPendingVersionsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public void AComplaintWithNoAnswer_CannotBeRevoked()
    {
        var cut = RenderReport(_complaint);

        Assert.True(cut.Find("button.pap-revoke").HasAttribute("disabled"));
        Assert.Single(cut.FindAll(".pap-why"));
    }

    [Fact]
    public void AnAnsweredComplaint_ShowsTheAnswer_AndEveryDecisionAsksForTheReason()
    {
        var cut = RenderReport(_complaint with { Response = "виправили", RespondedAt = Registered });
        Assert.Contains("виправили", cut.Find(".pap-facts").TextContent, StringComparison.Ordinal);

        cut.Find("button.pap-revoke").Click();
        _client.DidNotReceive().DecideReportAsync(Arg.Any<OperatorContext>(), Arg.Any<Guid>(), Arg.Any<OperatorReportDecision>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        Assert.Equal("true", cut.Find("textarea").GetAttribute("aria-invalid"));
        cut.Find("textarea").Change("порушення");
        cut.Find("button.pap-revoke").Click();

        _client.Received(1).DecideReportAsync(
            Arg.Is<OperatorContext>(o => o.Actor.Value == Operator), _complaint.Id, OperatorReportDecision.Revoke, "порушення", Arg.Any<CancellationToken>());
    }

    [Fact]
    public void TheReportForm_FromAVersionCard_SendsTheKindAndWhatHappened()
    {
        var cut = RenderVersion();
        cut.Find("button.pap-report-link").Click();
        cut.FindAll(".pap-kinds input")[1].Change(true);
        cut.Find("textarea").Change("листи");

        cut.Find("button.pap-confirm").Click();

        _client.Received(1).FileReportAsync(Arg.Any<OperatorContext>(), _journal.AppId, false, "листи", Arg.Any<CancellationToken>());
    }

    [Fact]
    public void TheReportForm_FromADeveloperCard_IsForThatApp_AndSecurityByDefault()
    {
        var cut = RenderDevelopers();
        Pick(_olena);
        cut.Find("button.pap-report-link").Click();
        cut.Find("textarea").Change("ключ відкритий");

        cut.Find("button.pap-confirm").Click();

        _client.Received(1).FileReportAsync(Arg.Any<OperatorContext>(), _olena.Apps[0].Id, true, "ключ відкритий", Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ASuspendedDevelopersCard_OffersNoReport()
    {
        var cut = RenderDevelopers();
        Pick(_taras);

        Assert.Empty(cut.FindAll("button.pap-report-link"));
    }
}
