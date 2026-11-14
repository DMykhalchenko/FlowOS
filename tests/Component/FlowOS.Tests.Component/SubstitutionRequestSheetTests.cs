// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-255 D21-S3 (#7432, board SubstReq): the asked teacher's answer — who asks, the class, how many are booked, until when she may answer; the dock «Back · Decline · Accept».
// (The test context runs the default resource, so the words assert the English values.)
public sealed class SubstitutionRequestSheetTests : FlowOSTestContext
{
    private static readonly PlatformActorId Actor = PlatformActorId.New();
    private static readonly Guid Studio = Guid.NewGuid();
    private static readonly Guid RequestId = Guid.NewGuid();

    private readonly ISubstitutionClient _client;
    private int _answered;

    public SubstitutionRequestSheetTests()
    {
        _client = Services.GetRequiredService<ISubstitutionClient>();
    }

    private static SubstitutionRequestForAsked Request(
        SubstitutionStatus status = SubstitutionStatus.Pending, SubstitutionScope scope = SubstitutionScope.ThisClass, int? capacity = 14) =>
        new(RequestId, status, scope, "Вечірня віньяса", new DateTimeOffset(2026, 10, 14, 16, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 10, 14, 17, 15, 0, TimeSpan.Zero), 9, capacity,
            new DateTimeOffset(2026, 10, 13, 15, 0, 0, TimeSpan.Zero), "Марія Бондар");

    private IRenderedComponent<SubstitutionRequestSheet> RenderSheet(SubstitutionRequestForAsked? request)
    {
        _client.GetForAskedAsync(Actor, Studio, RequestId, Arg.Any<CancellationToken>()).Returns(Task.FromResult(request));
        return Render<SubstitutionRequestSheet>(p => p
            .Add(x => x.Actor, Actor)
            .Add(x => x.StudioTenantId, Studio)
            .Add(x => x.RequestId, RequestId)
            .Add(x => x.OnAnswered, EventCallback.Factory.Create(this, () => _answered++)));
    }

    private string[] DockLabels() => [.. Services.GetRequiredService<ShellDockState>().Current!.Keys!.Select(k => k.Label)];

    private DockKey DockKeyOf(string label) => Services.GetRequiredService<ShellDockState>().Current!.Keys!.Single(k => k.Label == label);

    [Fact]
    public void ThePendingRequest_NamesTheClassWhoAsksAndHowManyAreBooked()
    {
        var cut = RenderSheet(Request());

        cut.WaitForAssertion(() => Assert.Contains("Вечірня віньяса", cut.Find(".srs-class").TextContent));
        Assert.Contains("Марія Бондар", cut.Find(".srs-who").TextContent);
        Assert.Contains("9 of 14", cut.Markup);
        Assert.Equal(["Back", "Decline", "Accept"], DockLabels());
    }

    [Fact]
    public void AClassWithNoLimit_ShowsTheBookedNumberAlone()
    {
        var cut = RenderSheet(Request(capacity: null));

        cut.WaitForAssertion(() => Assert.Contains("Вечірня віньяса", cut.Markup));
        Assert.DoesNotContain(" of ", cut.FindAll(".srs-row dd").First().TextContent);
    }

    [Fact]
    public void ThisClassSaysNothingOfTheSeries_AndASeriesSaysIt()
    {
        var single = RenderSheet(Request());
        single.WaitForAssertion(() => Assert.Contains("Вечірня віньяса", single.Markup));
        Assert.DoesNotContain("The whole series", single.Markup);

        var series = RenderSheet(Request(scope: SubstitutionScope.WholeSeries));
        series.WaitForAssertion(() => Assert.Contains("The whole series", series.Markup));
    }

    [Fact]
    public async Task Accept_ReportsTheAnswer_WithoutDeclining()
    {
        var cut = RenderSheet(Request());
        cut.WaitForAssertion(() => Assert.Contains("Accept", DockLabels()));

        await cut.InvokeAsync(() => DockKeyOf("Accept").OnClick.InvokeAsync());

        await _client.Received(1).AcceptAsync(Actor, Studio, RequestId, Arg.Any<CancellationToken>());
        await _client.DidNotReceiveWithAnyArgs().DeclineAsync(default, default, default, default);
        Assert.Equal(1, _answered);
    }

    [Fact]
    public async Task Decline_ReportsTheAnswer_WithoutAccepting()
    {
        var cut = RenderSheet(Request());
        cut.WaitForAssertion(() => Assert.Contains("Decline", DockLabels()));

        await cut.InvokeAsync(() => DockKeyOf("Decline").OnClick.InvokeAsync());

        await _client.Received(1).DeclineAsync(Actor, Studio, RequestId, Arg.Any<CancellationToken>());
        await _client.DidNotReceiveWithAnyArgs().AcceptAsync(default, default, default, default);
        Assert.Equal(1, _answered);
    }

    // A refusal at accept (she became busy between the read and the click) is SHOWN, not reported as an answer — the sheet stays and the request stays.
    [Fact]
    public async Task ARefusedAccept_IsShown_AndIsNotReportedAsAnAnswer()
    {
        var cut = RenderSheet(Request());
        cut.WaitForAssertion(() => Assert.Contains("Accept", DockLabels()));
        _client.AcceptAsync(Actor, Studio, RequestId, Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("schedule.slot_conflict")));

        await cut.InvokeAsync(() => DockKeyOf("Accept").OnClick.InvokeAsync());

        Assert.Equal(0, _answered);
        Assert.NotEmpty(cut.Find(".srs-notice").TextContent);
        Assert.Contains("Accept", DockLabels());
    }

    [Fact]
    public void ARequestThatIsNoLongerThere_SaysSo_AndOffersOnlyBack()
    {
        var cut = RenderSheet(null);

        cut.WaitForAssertion(() => Assert.Contains("no longer available", cut.Find(".srs-muted").TextContent));
        Assert.Equal(["Back"], DockLabels());
    }

    [Theory]
    [InlineData(SubstitutionStatus.Accepted)]
    [InlineData(SubstitutionStatus.Declined)]
    [InlineData(SubstitutionStatus.Expired)]
    [InlineData(SubstitutionStatus.Cancelled)]
    public void ARequestThatWasAnswered_IsNotAnsweredTwice(SubstitutionStatus status)
    {
        var cut = RenderSheet(Request(status));

        cut.WaitForAssertion(() => Assert.Contains("no longer available", cut.Find(".srs-muted").TextContent));
        Assert.Equal(["Back"], DockLabels());
    }
}
