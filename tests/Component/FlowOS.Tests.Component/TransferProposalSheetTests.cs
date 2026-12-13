using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Booking;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// D52-X69 (#12188; board EventMoveReceive) — the person's answer to a space's proposal to move their booking.
public sealed class TransferProposalSheetTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Now = new(2026, 10, 12, 10, 0, 0, TimeSpan.Zero);
    private readonly PlatformActorId _person = PlatformActorId.New();
    private readonly Guid _proposal = Guid.NewGuid();
    private readonly IRescheduleClient _reschedule = Substitute.For<IRescheduleClient>();

    private static TransferProposalView View(Guid proposal, TransferPriceChange change = TransferPriceChange.Same, long difference = 0) =>
        new(proposal, "Марія Бондар",
            new TransferProposalClassView("Вечірня віньяса", Now.AddDays(4), "Світлий зал"),
            new TransferProposalClassView("Вечірня віньяса", Now.AddDays(8), "Камерний зал"),
            SeatsTaken: 6, Capacity: 12, change, difference, ExpiresAtUtc: Now.AddDays(3));

    private IRenderedComponent<TransferProposalSheet> RenderSheet(TransferProposalView? view, Action? answered = null)
    {
        var client = Substitute.For<ITransferProposalClient>();
        client.GetAsync(_person, _proposal, Arg.Any<CancellationToken>()).Returns(view);
        Services.AddScoped(_ => client);
        Services.AddScoped(_ => _reschedule);
        return Render<TransferProposalSheet>(ps => ps
            .Add(p => p.Actor, _person)
            .Add(p => p.ProposalId, _proposal)
            .Add(p => p.OnAnswered, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => answered?.Invoke())));
    }

    private void Press(IRenderedComponent<TransferProposalSheet> cut, string label)
    {
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.Label == label));
        cut.InvokeAsync(() => dock.Current!.Keys!.Single(k => k.Label == label).OnClick.InvokeAsync());
    }

    [Fact]
    public void TheSheetNamesWhoProposes_BothClassesAndTheHeldSeat()
    {
        var cut = RenderSheet(View(_proposal));

        cut.WaitForAssertion(() => Assert.Contains("Марія Бондар", cut.Markup));
        Assert.Contains("Світлий зал", cut.Markup);
        Assert.Contains("Камерний зал", cut.Markup);
        Assert.NotEmpty(cut.FindAll("[data-testid=transfer-proposal-from]"));
        Assert.NotEmpty(cut.FindAll("[data-testid=transfer-proposal-to]"));
        Assert.NotEmpty(cut.FindAll("[data-testid=transfer-proposal-hold]"));
    }

    [Fact]
    public void TheHostsMessageIsQuoted_WithTheFirstName_AndAbsentWithoutOne()
    {
        var cut = RenderSheet(View(_proposal) with { Message = "У пт буде заміна залу" });

        Assert.Equal("«У пт буде заміна залу» — Марія", cut.WaitForElement("[data-testid=transfer-proposal-message]").TextContent.Trim());
    }

    [Fact]
    public void WithoutAMessage_ThereIsNoQuote()
    {
        var cut = RenderSheet(View(_proposal));

        cut.WaitForElement("[data-testid=transfer-proposal-money]");
        Assert.Empty(cut.FindAll("[data-testid=transfer-proposal-message]"));
    }

    [Fact]
    public void TheMoneyLineSaysWhatTheListPricesSay()
    {
        Assert.Contains("50", RenderSheet(View(_proposal, TransferPriceChange.Dearer, 5_000)).WaitForElement("[data-testid=transfer-proposal-money]").TextContent);
    }

    [Fact]
    public void Agreeing_AnswersThroughTheRescheduleClient_AndTellsThePage()
    {
        _reschedule.AcceptTransferProposalAsync(_person, _proposal, Arg.Any<CancellationToken>()).Returns(RescheduleOutcome.Rescheduled);
        var answered = false;
        var cut = RenderSheet(View(_proposal), () => answered = true);

        Press(cut, "Agree");

        cut.WaitForAssertion(() => Assert.True(answered));
    }

    [Fact]
    public void Keeping_AnswersThroughTheRescheduleClient_AndTellsThePage()
    {
        _reschedule.DeclineTransferProposalAsync(_person, _proposal, Arg.Any<CancellationToken>()).Returns(RescheduleOutcome.Rescheduled);
        var answered = false;
        var cut = RenderSheet(View(_proposal), () => answered = true);

        Press(cut, "Keep as is");

        cut.WaitForAssertion(() => Assert.True(answered));
    }

    [Fact]
    public void AnAnswerThatFindsTheProposalLapsed_SaysSo_AndDoesNotCloseTheRow()
    {
        _reschedule.AcceptTransferProposalAsync(_person, _proposal, Arg.Any<CancellationToken>()).Returns(RescheduleOutcome.ProposalExpired);
        var answered = false;
        var cut = RenderSheet(View(_proposal), () => answered = true);

        Press(cut, "Agree");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=transfer-proposal-gone]")));
        Assert.False(answered);
    }

    [Fact]
    public void AProposalThatIsNoLongerOpenSaysSo_AndOffersNoAnswer()
    {
        var cut = RenderSheet(view: null);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=transfer-proposal-gone]")));
        Assert.Empty(Services.GetRequiredService<ShellDockState>().Current!.Keys!);
    }
}
