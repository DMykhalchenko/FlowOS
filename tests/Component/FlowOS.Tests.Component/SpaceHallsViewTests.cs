// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Leasing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #7360 slice 2 — docs/ui/pages/admin/schedule/spec.md → «Зали», board W4-01. The read itself is pinned by SpaceHallsClientTests; these are about what the
// view does with an answer: the figure under a day is the sum over ALL halls (Q3), an hour that is not offered is an empty cell (Q6), a hall that is not for
// rent stays in the list with its own schedule only (Q7).
public sealed class SpaceHallsViewTests : FlowOSTestContext
{
    private static readonly DateOnly Monday = new(2026, 10, 19);
    private static readonly TenantId Tenant = TenantId.New();

    private static IReadOnlyList<HallCell> Cells(string pattern) => [.. pattern.Select(c => c switch
    {
        'f' => HallCell.Free,
        'r' => HallCell.Rented,
        'o' => HallCell.OwnSchedule,
        _ => HallCell.Empty,
    })];

    private static SpaceHall Hall(string name, bool rentable, string firstDay, string secondDay, int freeFirst, int freeSecond)
        => new(Guid.NewGuid(), name, 14, rentable, rentable ? 30_000 : 0, rentable ? 40_000 : 0,
        [
            new HallStripDay(Monday, Cells(firstDay), freeFirst),
            new HallStripDay(Monday.AddDays(1), Cells(secondDay), freeSecond),
        ]);

    private static SpaceHallsOverview TwoHalls() => new(
        [Monday, Monday.AddDays(1)],
        [
            Hall("Light hall", rentable: true, "ff.rroffffffff.", "ffffffffffffff.", 9, 12),
            Hall("Chamber hall", rentable: false, "ooo............", "...............", 0, 0),
        ]);

    // Owner ruling 7 Dec: a weekly offer runs to the end of the month, or of the next when fewer than three dates of the asked days remain.
    [Theory]
    [InlineData(2026, 12, 15, 2026, 12, 31)]
    [InlineData(2026, 12, 22, 2026, 12, 31)]
    [InlineData(2026, 12, 29, 2027, 1, 31)]
    [InlineData(2026, 12, 24, 2026, 12, 31)]
    [InlineData(2026, 12, 25, 2027, 1, 31)]
    public void ASeriesEndsWithTheMonth_OrTheNextWhenFewerThanThreeDatesRemain(int y, int m, int d, int ey, int em, int ed)
    {
        var end = SpaceHallSeekClient.SeriesEnd(HallSeekDays.Tuesday | HallSeekDays.Thursday, new DateOnly(y, m, d));

        Assert.Equal(new DateOnly(ey, em, ed), end);
    }

    [Fact]
    public async Task ALateMonthSeries_IsSentToTheEndOfTheNextMonth()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.LeasingSeekHall));
        var seek = Seek() with { FirstDate = new DateOnly(2026, 12, 29) };
        var client = new FakeSpaceHallSeekClient(seek);
        Services.AddSingleton<ISpaceHallSeekClient>(client);

        var cut = RenderView(new FakeSpaceHallsClient(TwoHalls()));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[name='hall-seek-offer']")));
        cut.Find("[name='hall-seek-offer']").Click();
        cut.WaitForAssertion(() => Assert.True(dock.Current!.Keys![0].Enabled));
        await cut.InvokeAsync(() => dock.Current!.Keys![0].OnClick.InvokeAsync());

        Assert.Equal(new DateOnly(2027, 1, 31), Assert.Single(client.Offers).Until);
    }

    private IRenderedComponent<SpaceHallsView> RenderView(FakeSpaceHallsClient client)
    {
        Services.AddSingleton<ISpaceHallsClient>(client);
        return Render<SpaceHallsView>(p => p.Add(x => x.Tenant, Tenant));
    }

    private static SpaceHallSeekRow Seek(HallSeekArrangement arrangement = HallSeekArrangement.Regular) => new(
        Guid.NewGuid(), "Maria Bondar", "maria-bondar", new HallSeekWhen(HallSeekDays.Tuesday | HallSeekDays.Thursday, HallSeekPartsOfDay.None, new TimeOnly(19, 0)),
        HallSeekDuration.OneAndHalfHours, arrangement, 40_000, 12, ["safety.shelter"], null,
        [new SpaceHallSeekHall(Guid.NewGuid(), "Camera", 14, false, new Dictionary<TimeOnly, long> { [new TimeOnly(19, 0)] = 75_000, [new TimeOnly(19, 30)] = 75_000 })],
        new DateOnly(2026, 12, 15));

    // D52-X63b (#12320 layer 3): «Шукають зал» sits beside the halls, with the teacher's name as the link to their public profile.
    [Fact]
    public void WhenTheFlagIsOn_TeachersLookingForAHall_AreListedWithTheirNameAsALinkToTheProfile()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.LeasingSeekHall));
        Services.AddSingleton<ISpaceHallSeekClient>(new FakeSpaceHallSeekClient(Seek()));

        var cut = RenderView(new FakeSpaceHallsClient(TwoHalls()));

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid=hall-seeks]")));
        var link = cut.Find(".sh-seek-who");
        Assert.Equal("Maria Bondar", link.TextContent.Trim());
        Assert.Equal("/p/maria-bondar", link.GetAttribute("href"));
        Assert.Contains("1.5 h", cut.Find(".sh-seek-meta").TextContent);
        Assert.Contains("up to 12", cut.Find(".sh-seek-meta").TextContent);
    }

    // D52-X63b (#12320 layer 4): «Запропонувати» opens the sheet on the first hall that is not offered yet, at the asked start, weekly for a regular request.
    [Fact]
    public async Task TheOfferKey_OpensTheSheet_AndTheDockKeySendsTheChoice()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.LeasingSeekHall));
        var seek = Seek();
        var client = new FakeSpaceHallSeekClient(seek);
        Services.AddSingleton<ISpaceHallSeekClient>(client);

        var cut = RenderView(new FakeSpaceHallsClient(TwoHalls()));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[name='hall-seek-offer']")));
        cut.Find("[name='hall-seek-offer']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid=hall-seek-offer]")));
        Assert.Contains("750", cut.Find("[data-testid=hall-seek-offer-price]").TextContent);
        cut.WaitForAssertion(() => Assert.True(dock.Current!.Keys![0].Enabled));

        await cut.InvokeAsync(() => dock.Current!.Keys![0].OnClick.InvokeAsync());

        var offer = Assert.Single(client.Offers);
        Assert.Equal(seek.RequestId, offer.RequestId);
        Assert.Equal(seek.Halls[0].HallId, offer.HallId);
        Assert.Equal(new TimeOnly(19, 0), offer.Start);
        Assert.True(offer.Weekly);
        Assert.Equal(new DateOnly(2026, 12, 31), offer.Until);
    }

    [Fact]
    public async Task ChoosingTheLaterWindowOfAOneOffRequest_SendsOneDate_WithoutASeries()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.LeasingSeekHall));
        var client = new FakeSpaceHallSeekClient(Seek(HallSeekArrangement.OneOff));
        Services.AddSingleton<ISpaceHallSeekClient>(client);

        var cut = RenderView(new FakeSpaceHallsClient(TwoHalls()));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[name='hall-seek-offer']")));
        cut.Find("[name='hall-seek-offer']").Click();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid=hall-seek-offer]")));
        cut.FindAll("[name='hall-seek-offer-start']")[1].Click();
        Assert.Empty(cut.FindAll("[name='hall-seek-offer-weekly']"));
        Assert.Contains("15", cut.FindAll("[name='hall-seek-offer-start']")[1].TextContent);
        cut.WaitForAssertion(() => Assert.True(dock.Current!.Keys![0].Enabled));

        await cut.InvokeAsync(() => dock.Current!.Keys![0].OnClick.InvokeAsync());

        var offer = Assert.Single(client.Offers);
        Assert.Equal(new TimeOnly(19, 30), offer.Start);
        Assert.False(offer.Weekly);
        Assert.Null(offer.Until);
    }

    // The teacher's ceiling is read for every window the host can pick: a later one that crosses into the evening tariff is not drawn.
    [Fact]
    public void AWindowThePriceCeilingDoesNotReach_IsNotDrawn_AndTheEveningTariffIsNamed()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.LeasingSeekHall));
        var seek = Seek();
        var hall = seek.Halls[0] with { QuotedKopecks = new Dictionary<TimeOnly, long> { [new TimeOnly(19, 0)] = 90_000 }, FlatKopecks = 60_000 };
        Services.AddSingleton<ISpaceHallSeekClient>(new FakeSpaceHallSeekClient(seek with { Halls = [hall] }));

        var cut = RenderView(new FakeSpaceHallsClient(TwoHalls()));
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[name='hall-seek-offer']")));
        cut.Find("[name='hall-seek-offer']").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[name='hall-seek-offer-start']")));
        Assert.Contains("evening rate", cut.Find("[data-testid=hall-seek-offer-price]").TextContent);
    }

    [Fact]
    public void ARequestWhoseEveryHallIsOffered_ShowsTheStateAndNoKey()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.LeasingSeekHall));
        var seek = Seek();
        Services.AddSingleton<ISpaceHallSeekClient>(new FakeSpaceHallSeekClient(seek with { Halls = [seek.Halls[0] with { Offered = true }] }));

        var cut = RenderView(new FakeSpaceHallsClient(TwoHalls()));

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid=hall-seek-offered]")));
        Assert.Empty(cut.FindAll("[name='hall-seek-offer']"));
    }

    // D52-X63t (board HallsSeekDeclined): a declined offer leaves the key AND a quiet line; an offer made again reads «Запропоновано» and the line goes.
    [Fact]
    public void ADeclinedRequest_KeepsItsKey_AndShowsTheQuietLine()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.LeasingSeekHall));
        Services.AddSingleton<ISpaceHallSeekClient>(new FakeSpaceHallSeekClient(Seek() with { Declined = true }));

        var cut = RenderView(new FakeSpaceHallsClient(TwoHalls()));

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid=hall-seek-declined]")));
        Assert.Equal("The teacher declined the offer", cut.Find("[data-testid=hall-seek-declined]").TextContent);
        Assert.Single(cut.FindAll("[name='hall-seek-offer']"));
    }

    [Fact]
    public void ADeclinedRequestOfferedAgain_ShowsTheStateAndNoLine()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.LeasingSeekHall));
        var seek = Seek() with { Declined = true };
        Services.AddSingleton<ISpaceHallSeekClient>(new FakeSpaceHallSeekClient(seek with { Halls = [seek.Halls[0] with { Offered = true }] }));

        var cut = RenderView(new FakeSpaceHallsClient(TwoHalls()));

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid=hall-seek-offered]")));
        Assert.Empty(cut.FindAll("[data-testid=hall-seek-declined]"));
    }

    [Fact]
    public void ADeclinedRequestWithOneHallOfferedAgain_HasNoLineAndKeepsTheOtherKey()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.LeasingSeekHall));
        var seek = Seek() with { Declined = true };
        var second = seek.Halls[0] with { HallId = Guid.NewGuid(), Name = "Second hall", Offered = false };
        Services.AddSingleton<ISpaceHallSeekClient>(new FakeSpaceHallSeekClient(seek with { Halls = [seek.Halls[0] with { Offered = true }, second] }));

        var cut = RenderView(new FakeSpaceHallsClient(TwoHalls()));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[name='hall-seek-offer']")));
        Assert.Empty(cut.FindAll("[data-testid=hall-seek-declined]"));
        Assert.NotEmpty(cut.FindAll("[name='hall-seek-offer']"));
    }

    [Fact]
    public void ARequestNobodyDeclined_HasNoQuietLine()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.LeasingSeekHall));
        Services.AddSingleton<ISpaceHallSeekClient>(new FakeSpaceHallSeekClient(Seek()));

        var cut = RenderView(new FakeSpaceHallsClient(TwoHalls()));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[name='hall-seek-offer']")));
        Assert.Empty(cut.FindAll("[data-testid=hall-seek-declined]"));
    }

    // D52-X63x (7), board HallsSeekClosed.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATeacherWhoAlreadyLeadsHere_IsMarked_NotHidden(bool leads)
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.LeasingSeekHall));
        Services.AddSingleton<ISpaceHallSeekClient>(new FakeSpaceHallSeekClient(Seek() with { LeadsHere = leads }));

        var cut = RenderView(new FakeSpaceHallsClient(TwoHalls()));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[name='hall-seek-offer']")));
        Assert.Equal(leads, cut.Find(".sh-seek-meta").TextContent.StartsWith("already teaches here · ", StringComparison.Ordinal));
    }

    // D52-X63t (4): the line stands on its own when no request is open, and the heading counts only open ones.
    [Fact]
    public void AClosedElsewhereRequest_IsOneQuietLine_EvenWithNoOpenRequest()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.LeasingSeekHall));
        Services.AddSingleton<ISpaceHallSeekClient>(new FakeSpaceHallSeekClient
        {
            Closed = [new SpaceHallSeekClosed("Iryna S.", HallSeekDays.Friday, new TimeOnly(18, 0))],
        });

        var cut = RenderView(new FakeSpaceHallsClient(TwoHalls()));

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid=hall-seek-closed]")));
        var line = cut.Find("[data-testid=hall-seek-closed]").TextContent;
        Assert.StartsWith("Iryna S. · ", line, StringComparison.Ordinal);
        Assert.EndsWith(" 18:00 — request closed, another hall was chosen", line, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll(".sh-seek .sh-reqs-count"));
        Assert.Empty(cut.FindAll("[name='hall-seek-offer']"));
    }

    [Fact]
    public void WhenTheFlagIsOff_NoTeacherRequestIsReadOrShown()
    {
        Services.AddSingleton<ISpaceHallSeekClient>(new FakeSpaceHallSeekClient(Seek()));

        var cut = RenderView(new FakeSpaceHallsClient(TwoHalls()));

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".sh-day").Count));
        Assert.Empty(cut.FindAll("[data-testid=hall-seeks]"));
    }

    [Fact]
    public void TheFigureUnderADay_IsTheSumOfFreeHoursOverAllHalls()
    {
        var cut = RenderView(new FakeSpaceHallsClient(TwoHalls()));

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".sh-day").Count));
        Assert.Equal(["9 h", "12 h"], cut.FindAll(".sh-free").Select(e => e.TextContent.Trim()));
    }

    [Fact]
    public void EachHallHasAStripOfFifteenHourCells_DrawnByKind()
    {
        var cut = RenderView(new FakeSpaceHallsClient(TwoHalls()));

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".sh-strip").Count));
        var light = cut.FindAll(".sh-strip")[0].Children;
        Assert.Equal(15, light.Length);
        Assert.Contains("sh-cell--free", light[0].ClassName);
        Assert.Contains("sh-cell--rented", light[3].ClassName);
        Assert.Contains("sh-cell--own", light[5].ClassName);
        Assert.Contains("sh-cell--empty", light[2].ClassName);
    }

    [Fact]
    public void AnHourNotOffered_IsAnEmptyCell_NotAFreeOne()
    {
        var cut = RenderView(new FakeSpaceHallsClient(TwoHalls()));

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".sh-strip").Count));
        var chamber = cut.FindAll(".sh-strip")[1].Children;
        Assert.DoesNotContain(chamber, c => c.ClassName!.Contains("sh-cell--free"));
        Assert.Equal(3, chamber.Count(c => c.ClassName!.Contains("sh-cell--own")));
    }

    [Fact]
    public void AHallNotForRent_StaysInTheList_WithTheNote_AndNoPrice()
    {
        var cut = RenderView(new FakeSpaceHallsClient(TwoHalls()));

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".sh-hall").Count));
        var chamber = cut.FindAll(".sh-hall")[1];
        Assert.Contains("Not for rent", chamber.QuerySelector(".sh-price--off")!.TextContent);
        Assert.DoesNotContain("₴", chamber.TextContent);
        Assert.Contains("300 / 400 ₴", cut.FindAll(".sh-hall")[0].TextContent);
    }

    [Fact]
    public void ThePrice_IsWholeHryvniasWhenWhole_AndKopecksWhenNot()
    {
        var overview = new SpaceHallsOverview(
            [Monday],
            [new SpaceHall(Guid.NewGuid(), "Light hall", 14, true, 12_550, 40_000, [new HallStripDay(Monday, Cells("fffffffffffffff"), 15)])]);

        var cut = RenderView(new FakeSpaceHallsClient(overview));

        cut.WaitForAssertion(() => Assert.Contains("125.50 / 400 ₴", cut.Find(".sh-price").TextContent));
    }

    [Fact]
    public void TheStripName_ListsWhereTheHallIsFree_AsRanges()
    {
        var cut = RenderView(new FakeSpaceHallsClient(TwoHalls()));

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".sh-strip").Count));
        Assert.Equal("Light hall: free 7–9, 13–21", cut.FindAll(".sh-strip")[0].GetAttribute("aria-label"));
        Assert.Equal("Chamber hall: no free hours", cut.FindAll(".sh-strip")[1].GetAttribute("aria-label"));
    }

    [Fact]
    public void TappingAnotherDay_ShowsThatDaysStrip()
    {
        var cut = RenderView(new FakeSpaceHallsClient(TwoHalls()));
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".sh-day").Count));
        Assert.Equal("true", cut.FindAll(".sh-day")[0].GetAttribute("aria-pressed"));

        cut.FindAll(".sh-day")[1].Click();

        Assert.Equal("true", cut.FindAll(".sh-day")[1].GetAttribute("aria-pressed"));
        Assert.Equal("false", cut.FindAll(".sh-day")[0].GetAttribute("aria-pressed"));
        Assert.Equal(14, cut.FindAll(".sh-strip")[0].Children.Count(c => c.ClassName!.Contains("sh-cell--free")));
    }

    [Fact]
    public void AfterTheViewLoadsForAnotherTenant_TheSwipeIsBoundAgainToTheNewLayout()
    {
        var cut = RenderView(new FakeSpaceHallsClient(TwoHalls()));
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".sh-day").Count));
        cut.WaitForAssertion(() => Assert.Single(HallDaysModule.Invocations["attach"]));

        cut.Render(p => p.Add(x => x.Tenant, TenantId.New()));

        cut.WaitForAssertion(() => Assert.Equal(2, HallDaysModule.Invocations["attach"].Count()));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(-1, 0)]
    public async Task ASwipe_MovesToTheNeighbouringDay_LikeATap(int direction, int expectedPressed)
    {
        var cut = RenderView(new FakeSpaceHallsClient(TwoHalls()));
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".sh-day").Count));
        if (direction < 0)
            cut.FindAll(".sh-day")[1].Click();

        await cut.InvokeAsync(() => cut.Instance.SwipeDay(direction));

        Assert.Equal("true", cut.FindAll(".sh-day")[expectedPressed].GetAttribute("aria-pressed"));
        Assert.Single(cut.FindAll(".sh-day"), d => d.GetAttribute("aria-pressed") == "true");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public async Task ASwipePastTheFirstOrTheLastDay_DoesNothing(int direction)
    {
        var cut = RenderView(new FakeSpaceHallsClient(TwoHalls()));
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".sh-day").Count));
        var pressed = direction < 0 ? 0 : 1;
        if (direction > 0)
            cut.FindAll(".sh-day")[1].Click();

        await cut.InvokeAsync(() => cut.Instance.SwipeDay(direction));

        Assert.Equal("true", cut.FindAll(".sh-day")[pressed].GetAttribute("aria-pressed"));
    }

    [Fact]
    public void AFailedRead_ShowsTheErrorState_AndRetryLoadsAgain()
    {
        var client = new FakeSpaceHallsClient(TwoHalls()) { Failure = new InvalidOperationException("boom") };
        var cut = RenderView(client);
        cut.WaitForAssertion(() => Assert.Contains("Could not load the halls", cut.Markup));
        Assert.Empty(cut.FindAll(".sh-strip"));

        client.Failure = null;
        cut.Find("button").Click();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".sh-strip").Count));
        Assert.Equal(2, client.Loads);
    }

    // Slice 3 — the block «Запити на оренду» (D16-R3): only what still waits for the studio; under automatic confirmation there is none, so no block.
    private static HallRequestRow Request(string who, int hour) => new(
        Guid.NewGuid(), Guid.NewGuid(), "Chamber hall", who,
        new DateTimeOffset(2030, 10, 30, hour, 0, 0, TimeSpan.FromHours(2)), new DateTimeOffset(2030, 10, 30, hour + 1, 0, 0, TimeSpan.FromHours(2)));

    [Fact]
    public void WithNoRequestWaiting_ThereIsNoBlock()
    {
        var cut = RenderView(new FakeSpaceHallsClient(TwoHalls()));

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".sh-hall").Count));
        Assert.Empty(cut.FindAll(".sh-reqs"));
    }

    [Fact]
    public void AWaitingRequest_IsARowWithItsTime_Requester_Hall_AndConfirm()
    {
        var cut = RenderView(new FakeSpaceHallsClient(TwoHalls(), [Request("Maria B.", 18)]));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sh-req")));
        var row = cut.Find(".sh-req");
        Assert.Contains("18:00–19:00", row.QuerySelector(".sh-req-when")!.TextContent);
        Assert.Equal("Maria B. · Chamber hall", row.QuerySelector(".sh-req-who")!.TextContent.Trim());
        Assert.Equal("Confirm", row.QuerySelector("button")!.TextContent.Trim());
        Assert.Contains("1", cut.Find(".sh-reqs-count").TextContent);
    }

    [Fact]
    public void ARequesterWithNoName_IsNamedByRole_NotLeftBlank()
    {
        var cut = RenderView(new FakeSpaceHallsClient(TwoHalls(), [Request(null!, 18)]));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sh-req")));
        Assert.StartsWith("Teacher · ", cut.Find(".sh-req-who").TextContent.Trim());
    }

    [Fact]
    public void Confirming_AsksTheCommand_AndTheRowLeaves_AndTheBlockWithIt()
    {
        var request = Request("Maria B.", 18);
        var client = new FakeSpaceHallsClient(TwoHalls(), [request]);
        var cut = RenderView(client);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sh-req")));

        cut.Find(".sh-req-confirm").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".sh-reqs")));
        Assert.Equal([request.RequestId], client.Confirmed);
    }

    [Fact]
    public void ARefusalOfTheDomain_IsShownUnderItsRow_InWords_AndTheRowStays()
    {
        var client = new FakeSpaceHallsClient(TwoHalls(), [Request("Maria B.", 18)])
        {
            ConfirmFailure = new InvalidOperationException("hall_rental.window_taken"),
        };
        var cut = RenderView(client);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sh-req")));

        cut.Find(".sh-req-confirm").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sh-req-error")));
        Assert.Contains("already taken", cut.Find(".sh-req-error").TextContent);
        Assert.Single(cut.FindAll(".sh-req"));
        Assert.False(cut.Find(".sh-req-confirm").HasAttribute("disabled"));
    }

    [Fact]
    public void AnUnexpectedFailure_IsShownAsAGenericLine_NotTheCode()
    {
        var client = new FakeSpaceHallsClient(TwoHalls(), [Request("Maria B.", 18)]) { ConfirmFailure = new TimeoutException("boom") };
        var cut = RenderView(client);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sh-req")));

        cut.Find(".sh-req-confirm").Click();

        cut.WaitForAssertion(() => Assert.Contains("Could not confirm", cut.Find(".sh-req-error").TextContent));
        Assert.DoesNotContain("boom", cut.Markup);
    }

    // #9047 (board DeskHalls) — the side column: the requests and the row «Правила оренди» beside the halls (from 1024 px), after the legend on the phone.
    private static RentalTermsDto Rules(string confirmation = "Manual", int minimumMinutes = 60) => new(
        null, true, 30_000, 40_000, new TimeOnly(18, 0), 22 * 60, false, confirmation, 24, [], [], true, minimumMinutes);

    private IRenderedComponent<SpaceHallsView> RenderWithRules(RentalTermsDto? rules, FakeSpaceHallsClient? client = null)
    {
        Services.AddSingleton<IRentalTermsClient>(new PremisesWizardHostTests.FakeRentalTermsClient { StudioRow = rules });
        return RenderView(client ?? new FakeSpaceHallsClient(TwoHalls(), [Request("Maria B.", 18)]));
    }

    [Fact]
    public void TheHalls_AndTheSideColumn_StandInTwoColumns_TheRequestsAndRulesOnlyInTheSide()
    {
        var cut = RenderWithRules(Rules());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sh-side .sh-req")));
        Assert.Equal(2, cut.FindAll(".sh-main .sh-hall").Count);
        Assert.Single(cut.FindAll(".sh-main .sh-legend"));
        Assert.Empty(cut.FindAll(".sh-main .sh-reqs"));
        Assert.Single(cut.FindAll(".sh-side .sh-rules"));
    }

    [Fact]
    public void TheRulesRow_NamesTheRules_AndSaysHowARequestIsConfirmedAndTheShortestRental()
    {
        var cut = RenderWithRules(Rules());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sh-rules")));
        Assert.Equal("Rental rules", cut.Find(".sh-rules-lbl").TextContent.Trim());
        Assert.Equal("manual · from 1 h", cut.Find(".sh-rules-val").TextContent.Trim());
    }

    [Fact]
    public void TheRulesRow_StaysWhenNoRequestWaits()
    {
        var cut = RenderWithRules(Rules("Auto", 30), new FakeSpaceHallsClient(TwoHalls()));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sh-rules")));
        Assert.Empty(cut.FindAll(".sh-reqs"));
        Assert.Equal("automatic · from 30 min", cut.Find(".sh-rules-val").TextContent.Trim());
    }

    [Fact]
    public void WithNoRulesRowOfTheStudio_ThereIsNoRulesRow()
    {
        var cut = RenderWithRules(null);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".sh-hall").Count));
        Assert.Empty(cut.FindAll(".sh-rules"));
    }

    [Fact]
    public void TappingTheRulesRow_OpensTheSheetOfTheRules()
    {
        var cut = RenderWithRules(Rules());
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sh-rules")));

        cut.Find(".sh-rules").Click();

        Assert.NotEmpty(cut.FindComponents<FlowOS.Web.Components.Pages.Practitioner.HallRulesSheet>());
    }
}
