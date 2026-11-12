// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #8518 (board HostingRequestAuthor): the teacher's own pending request to a studio — the facts she asked for, the note, and ONE dock key, «Cancel request» (a sheet has no «Back», D52-E2).
// (The test context runs the default resource, so the words assert the English values.)
public sealed class HostingRequestAuthorSheetTests : FlowOSTestContext
{
    private static readonly PlatformActorId Actor = PlatformActorId.New();
    private static readonly Guid Studio = Guid.NewGuid();
    private static readonly Guid RequestId = Guid.NewGuid();

    private readonly IHostingRequestClient _client;
    private int _closed;
    private int _cancelled;

    public HostingRequestAuthorSheetTests()
    {
        _client = Services.GetRequiredService<IHostingRequestClient>();
    }

    private static MyRequestRow Row(ClassFormat format = ClassFormat.InPerson, int? seats = 14, long? price = 35000) =>
        new(RequestId, MyRequestKind.Pending, "Вечірня віньяса", "Йога-лофт «Тиша»", new DateTimeOffset(2026, 10, 14, 16, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 10, 12, 9, 0, 0, TimeSpan.Zero),
            Studio, new DateTimeOffset(2026, 10, 14, 17, 15, 0, TimeSpan.Zero), seats, price, format);

    private IRenderedComponent<HostingRequestAuthorSheet> RenderSheet(MyRequestRow row) =>
        Render<HostingRequestAuthorSheet>(p => p
            .Add(x => x.Actor, Actor)
            .Add(x => x.Request, row)
            .Add(x => x.OnClose, EventCallback.Factory.Create(this, () => _closed++))
            .Add(x => x.OnCancelled, EventCallback.Factory.Create(this, () => _cancelled++)));

    private string[] DockLabels() => [.. Services.GetRequiredService<ShellDockState>().Current!.Keys!.Select(k => k.Label)];

    [Fact]
    public void TheSheet_SaysWhatShaskedFor_AndTheDockIsTheOneKeyCancelRequest()
    {
        var cut = RenderSheet(Row());

        cut.WaitForAssertion(() => Assert.Contains("Вечірня віньяса", cut.Find(".hra-title").TextContent));
        Assert.Contains("You sent a request", cut.Find(".hra-eyebrow").TextContent);
        Assert.Contains("Йога-лофт «Тиша»", cut.Markup);
        Assert.Equal(["Cancel request"], DockLabels());                                   // no «Back»: a sheet closes by swipe, scrim or Escape
        var rows = cut.FindAll(".hra-row").Select(r => r.TextContent).ToList();
        Assert.Contains(rows, r => r.Contains("the studio will assign a hall"));            // the hall is the studio's to assign
        Assert.Contains(rows, r => r.Contains("14 seats") && r.Contains("350"));            // the seats and the price she asked for
        Assert.Contains("The studio will see the request in", cut.Find(".hra-note").TextContent);
    }

    [Fact]
    public void AnOnlineClass_HasNoHallLine_AndAFreeOneSaysFree()
    {
        var cut = RenderSheet(Row(ClassFormat.Online, 8, null));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".hra-row")));
        var rows = cut.FindAll(".hra-row").Select(r => r.TextContent).ToList();
        Assert.Contains(rows, r => r.Contains("online"));
        Assert.DoesNotContain(rows, r => r.Contains("the studio will assign a hall"));
        Assert.Contains(rows, r => r.Contains("8 seats") && r.Contains("free"));
    }

    [Fact]
    public void TheCancelKey_IsNeutral_BecauseTheDestructiveKeyIsTheConfirmationStepsAlone()
    {
        RenderSheet(Row());

        var key = Services.GetRequiredService<ShellDockState>().Current!.Keys!.Single();
        Assert.Equal("Cancel request", key.Label);
        Assert.NotEqual(DockKeyKind.Danger, key.Kind);   // DockDangerKeyRatchetGuardTests: Danger outside FlowConfirmStep is the old shape
    }

    [Fact]
    public async Task CancelRequest_OpensTheConfirmationStep_AndOnlyTheStepsKeyWithdrawsIt()
    {
        var cut = RenderSheet(Row());
        cut.WaitForAssertion(() => Assert.Equal(["Cancel request"], DockLabels()));

        await cut.InvokeAsync(() => Services.GetRequiredService<ShellDockState>().Current!.Keys!.Single().OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-confirm-step]")));
        Assert.Equal(["Back", "Cancel request"], DockLabels());               // the step owns the dock: «Back» leaves it, the destructive key withdraws
        await _client.DidNotReceive().CancelMyRequestAsync(Arg.Any<PlatformActorId>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());

        await cut.InvokeAsync(() => Services.GetRequiredService<ShellDockState>().Current!.Keys!.Single(k => k.Label == "Cancel request").OnClick.InvokeAsync());

        await _client.Received(1).CancelMyRequestAsync(Actor, Studio, RequestId, Arg.Any<CancellationToken>());
        Assert.Equal(1, _cancelled);
    }

    [Fact]
    public async Task Back_LeavesTheConfirmationStep_WithTheRequestStillThere()
    {
        var cut = RenderSheet(Row());
        cut.WaitForAssertion(() => Assert.Equal(["Cancel request"], DockLabels()));
        await cut.InvokeAsync(() => Services.GetRequiredService<ShellDockState>().Current!.Keys!.Single().OnClick.InvokeAsync());
        cut.WaitForAssertion(() => Assert.Equal(["Back", "Cancel request"], DockLabels()));

        await cut.InvokeAsync(() => Services.GetRequiredService<ShellDockState>().Current!.Keys!.Single(k => k.Label == "Back").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Equal(["Cancel request"], DockLabels()));
        Assert.Empty(cut.FindAll("[data-confirm-step]"));
        Assert.Equal(0, _cancelled);
    }

    // The studio answered between the read of her calendar and her tap: the domain refuses, the step SAYS so and stays — it does not report a withdrawal that did not happen.
    [Fact]
    public async Task ARefusal_IsShownOnTheStep_NotReportedAsAWithdrawal()
    {
        _client.CancelMyRequestAsync(Actor, Studio, RequestId, Arg.Any<CancellationToken>()).Returns(Task.FromException(new InvalidOperationException("slot_hosting.not_pending")));
        var cut = RenderSheet(Row());
        cut.WaitForAssertion(() => Assert.Equal(["Cancel request"], DockLabels()));
        await cut.InvokeAsync(() => Services.GetRequiredService<ShellDockState>().Current!.Keys!.Single().OnClick.InvokeAsync());
        cut.WaitForAssertion(() => Assert.Equal(["Back", "Cancel request"], DockLabels()));

        await cut.InvokeAsync(() => Services.GetRequiredService<ShellDockState>().Current!.Keys!.Single(k => k.Label == "Cancel request").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=alert]")));
        Assert.Equal(0, _cancelled);
    }
}
