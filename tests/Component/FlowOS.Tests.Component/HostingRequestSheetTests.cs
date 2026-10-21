// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #7431 S6d (board HostingRequest): the studio's answer to a teacher's request — who asks, the class, the hall the studio would give and whether it is free; the dock «Back · Decline · Confirm».
// (The test context runs the default resource, so the words assert the English values.)
public sealed class HostingRequestSheetTests : FlowOSTestContext
{
    private static readonly PlatformActorId Actor = PlatformActorId.New();
    private static readonly Guid Studio = Guid.NewGuid();
    private static readonly Guid RequestId = Guid.NewGuid();
    private static readonly HallId BigHall = HallId.New();

    private readonly IHostingRequestClient _client;
    private int _closed;
    private int _answered;

    public HostingRequestSheetTests()
    {
        _client = Services.GetRequiredService<IHostingRequestClient>();
    }

    private static HostingRequestForStudio Request(
        SlotHostingStatus status = SlotHostingStatus.Pending, ClassFormat format = ClassFormat.InPerson, params HostingRequestHallOption[] halls) =>
        new(RequestId, status, "Вечірня віньяса", new DateTimeOffset(2026, 10, 28, 16, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 10, 28, 17, 15, 0, TimeSpan.Zero), 16, "Hatha", 35000, format,
            "Олена Коваль", halls);

    private IRenderedComponent<HostingRequestSheet> RenderSheet(HostingRequestForStudio? request)
    {
        _client.GetForStudioAsync(Actor, Studio, RequestId, Arg.Any<CancellationToken>()).Returns(Task.FromResult(request));
        return Render<HostingRequestSheet>(p => p
            .Add(x => x.Actor, Actor)
            .Add(x => x.StudioTenantId, Studio)
            .Add(x => x.RequestId, RequestId)
            .Add(x => x.OnClose, EventCallback.Factory.Create(this, () => _closed++))
            .Add(x => x.OnAnswered, EventCallback.Factory.Create(this, () => _answered++)));
    }

    private string[] DockLabels() => [.. Services.GetRequiredService<ShellDockState>().Current!.Keys!.Select(k => k.Label)];

    private DockKey DockKeyOf(string label) => Services.GetRequiredService<ShellDockState>().Current!.Keys!.Single(k => k.Label == label);

    [Fact]
    public void AFreeFittingHall_IsOffered_AndTheClassIsShownWithWhoAsks()
    {
        var cut = RenderSheet(Request(halls: [new HostingRequestHallOption(BigHall, "Великий зал", 20, Fits: true, IsFree: true)]));

        cut.WaitForAssertion(() => Assert.Contains("Олена Коваль", cut.Find(".hrs-who").TextContent));
        Assert.Contains("wants to hold a class with you", cut.Find(".hrs-who").TextContent);
        Assert.Contains("Вечірня віньяса", cut.Markup);
        Assert.Contains("Великий зал · free", cut.Markup);
        Assert.Equal(["Back", "Decline", "Confirm"], DockLabels());
    }

    [Fact]
    public async Task Confirm_AssignsTheOfferedHall_AndReportsTheAnswer()
    {
        var cut = RenderSheet(Request(halls: [new HostingRequestHallOption(BigHall, "Великий зал", 20, true, true)]));
        cut.WaitForAssertion(() => Assert.Contains("Confirm", DockLabels()));

        await cut.InvokeAsync(() => DockKeyOf("Confirm").OnClick.InvokeAsync());

        await _client.Received(1).ConfirmAsync(Actor, Studio, RequestId, BigHall.Value, Arg.Any<CancellationToken>());
        Assert.Equal(1, _answered);
    }

    // Review of #8243: a refusal at confirm (the hall was taken between the read and the click) is SHOWN, not reported as an answer — the sheet stays, the request stays.
    [Fact]
    public async Task ARefusedConfirm_IsShown_AndIsNotReportedAsAnAnswer()
    {
        var cut = RenderSheet(Request(halls: [new HostingRequestHallOption(BigHall, "Великий зал", 20, true, true)]));
        cut.WaitForAssertion(() => Assert.Contains("Confirm", DockLabels()));
        _client.ConfirmAsync(Actor, Studio, RequestId, BigHall.Value, Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("schedule.hall_unavailable")));

        await cut.InvokeAsync(() => DockKeyOf("Confirm").OnClick.InvokeAsync());

        Assert.Equal(0, _answered);
        Assert.NotEmpty(cut.Find(".hrs-notice").TextContent);
        Assert.Contains("Confirm", DockLabels());
    }

    [Fact]
    public async Task Decline_ReportsTheAnswer_WithoutConfirming()
    {
        var cut = RenderSheet(Request(halls: [new HostingRequestHallOption(BigHall, "Великий зал", 20, true, true)]));
        cut.WaitForAssertion(() => Assert.Contains("Decline", DockLabels()));

        await cut.InvokeAsync(() => DockKeyOf("Decline").OnClick.InvokeAsync());

        await _client.Received(1).DeclineAsync(Actor, Studio, RequestId, Arg.Any<CancellationToken>());
        await _client.DidNotReceiveWithAnyArgs().ConfirmAsync(default, default, default, default, default);
        Assert.Equal(1, _answered);
    }

    [Fact]
    public void WithNoFreeHall_ConfirmIsDisabled_AndTheHallIsShownBusy()
    {
        var cut = RenderSheet(Request(halls: [new HostingRequestHallOption(BigHall, "Великий зал", 20, true, false)]));

        cut.WaitForAssertion(() => Assert.Contains("Великий зал · busy", cut.Markup));
        Assert.False(DockKeyOf("Confirm").Enabled);
        Assert.True(DockKeyOf("Decline").Enabled);
    }

    [Fact]
    public void AnOnlineClass_NeedsNoHall_AndCanBeConfirmed()
    {
        var cut = RenderSheet(Request(format: ClassFormat.Online));

        cut.WaitForAssertion(() => Assert.Contains("Confirm", DockLabels()));
        Assert.DoesNotContain("Hall", cut.FindAll(".hrs-row dt").Select(d => d.TextContent));
        Assert.True(DockKeyOf("Confirm").Enabled);
    }

    [Fact]
    public void ARequestThatIsNoLongerThere_SaysSo_AndOffersOnlyBack()
    {
        var cut = RenderSheet(null);

        cut.WaitForAssertion(() => Assert.Contains("no longer available", cut.Find(".hrs-muted").TextContent));
        Assert.Equal(["Back"], DockLabels());
    }

    [Fact]
    public void AnAnsweredRequest_IsNotAnsweredTwice()
    {
        var cut = RenderSheet(Request(SlotHostingStatus.Confirmed));

        cut.WaitForAssertion(() => Assert.Contains("no longer available", cut.Find(".hrs-muted").TextContent));
        Assert.Equal(["Back"], DockLabels());
    }
}
