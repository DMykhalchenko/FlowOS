// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Booking;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #12188 layer 3 (owner 05.12, D52-X65; boards EventStudentActions, EventStudentActionsPhoneHidden, EventDesk) — the host of the space opens a booked row: at 390 a sheet with the person,
// «Написати» (only with an account), «Подзвонити» (the number, or «номер приховано») and «Скасувати запис»; at 1440 «Написати» and «⋯» on the row, and «⋯» opens the same call and cancel.
public sealed class EventOwnerRowActionsTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Start = new(2031, 3, 14, 17, 0, 0, TimeSpan.Zero);

    private static readonly Guid IrynaActor = Guid.NewGuid();

    private static readonly ClassRosterRow Iryna = new(Guid.NewGuid(), Guid.NewGuid(), "Ірина Шевчук", true, "Confirmed", "болить коліно", BookingPaymentMark.Paid, RosterEntryPoint.PublicPage, 30000, ActorId: IrynaActor);

    private static readonly ClassRosterRow Typed = new(Guid.NewGuid(), Guid.NewGuid(), "Анна Мороз", false, "Confirmed", null, BookingPaymentMark.Membership, null);

    // Her order owes 150 ₴ on a 300 ₴ class (a first-visit price): the menu must name the order's sum, the one «Прийняти оплату» takes (review of #12205).
    private static readonly ClassRosterRow Unpaid = new(Guid.NewGuid(), Guid.NewGuid(), "Тетяна Гнатюк", false, "Confirmed", null, BookingPaymentMark.AwaitingPayment, null, DueKopecks: 15000);

    // An order that names no sum yet (its event not drained): nothing the menu could promise.
    private static readonly ClassRosterRow NoDue = new(Guid.NewGuid(), Guid.NewGuid(), "Олег П.", false, "Confirmed", null, BookingPaymentMark.AwaitingPayment, null);

    private static readonly ClassRosterRow PartPaid = new(Guid.NewGuid(), Guid.NewGuid(), "Леся Коваленко", false, "Confirmed", null, BookingPaymentMark.AwaitingPayment, null, PaidKopecks: 10000, OwedKopecks: 20000);

    private static ClassRosterView Roster(params ClassRosterRow[] rows)
        => new(ClassRosterRole.Space, 12, rows.Length, 0, 1, 1, 0, 30000, rows, []);

    private readonly List<ClassRosterRow> _asked = [];
    private readonly List<Guid> _written = [];
    private readonly List<ClassRosterRow> _cancelled = [];
    private readonly List<ClassRosterRow> _paid = [];
    private readonly List<ClassRosterRow> _moved = [];
    private readonly List<ClassRosterRow> _withdrawn = [];

    private IRenderedComponent<EventOwnerView> Draw(ClassRosterContact? contact, bool actions = true, bool canCancel = true, Guid? ownBooking = null, params ClassRosterRow[] rows)
        => Render<EventOwnerView>(p => p
            .Add(c => c.Title, "Вечірня віньяса")
            .Add(c => c.StartUtc, Start).Add(c => c.EndUtc, Start.AddHours(1))
            .Add(c => c.SpaceName, "Простір Дихання")
            .Add(c => c.LeaderName, "Олена Коваль")
            .Add(c => c.YouLead, ownBooking is null)
            .Add(c => c.OwnBookingId, ownBooking)
            .Add(c => c.Roster, Roster(rows.Length == 0 ? [Iryna, Typed] : rows))
            .Add(c => c.OnAdd, EventCallback.Empty)
            .Add(c => c.RowActions, actions)
            .Add(c => c.CanCancelSeat, canCancel)
            .Add(c => c.LoadContact, row =>
            {
                _asked.Add(row);
                return Task.FromResult(contact);
            })
            .Add(c => c.OnWrite, EventCallback.Factory.Create<Guid>(this, a => _written.Add(a)))
            .Add(c => c.OnCancelSeat, EventCallback.Factory.Create<ClassRosterRow>(this, r => _cancelled.Add(r)))
            .Add(c => c.PriceKopecks, 30000)
            .Add(c => c.OnMove, EventCallback.Factory.Create<ClassRosterRow>(this, r => _moved.Add(r)))
            .Add(c => c.OnWithdrawMove, EventCallback.Factory.Create<ClassRosterRow>(this, r => _withdrawn.Add(r)))
            .Add(c => c.OnTakePayment, EventCallback.Factory.Create<ClassRosterRow>(this, r => _paid.Add(r))));

    [Fact]
    public void WithoutRowActions_ARowIsNoKey_AndNothingIsRead()
    {
        var cut = Draw(new ClassRosterContact("+380671112233", false, IrynaActor), actions: false);

        Assert.Equal(2, cut.FindAll("[data-testid=eov-row]").Count);
        Assert.Empty(cut.FindAll("[data-testid=eov-row-open], [data-testid=eov-more-key], [data-testid=eov-write-key]"));
        Assert.Empty(_asked);
    }

    [Fact]
    public void OpeningARow_ShowsThePerson_WriteCallAndCancel_WithTheRefundLine()
    {
        var cut = Draw(new ClassRosterContact("+380671112233", false, IrynaActor));
        Assert.Empty(_asked);

        cut.FindAll("[data-testid=eov-row-open]")[0].Click();

        var sheet = cut.Find("[data-testid=eov-acts]");
        var text = sheet.TextContent.Replace(" ", " ");
        Assert.Contains("Ірина Шевчук", text);
        Assert.Contains("first time", text);
        Assert.Contains("paid 300 ₴ · ", text);
        Assert.Contains("note: болить коліно", text);
        Assert.Contains("a conversation in FlowOS", sheet.QuerySelector("[data-testid=eov-act-write]")!.TextContent);
        Assert.Equal("tel:+380671112233", sheet.QuerySelector("[data-testid=eov-act-call]")!.GetAttribute("href"));
        Assert.Contains("+380671112233", sheet.QuerySelector("[data-testid=eov-act-call]")!.TextContent);
        Assert.Contains("we refund 300 ₴ · the seat goes to the queue", sheet.QuerySelector("[data-testid=eov-act-cancel]")!.TextContent.Replace(" ", " "));
        Assert.Equal([Iryna], _asked);
    }

    [Fact]
    public void Write_OpensTheConversationWithTheRowsAccount()
    {
        var cut = Draw(null);

        cut.FindAll("[data-testid=eov-row-open]")[0].Click();
        cut.Find("[data-testid=eov-act-write]").Click();

        Assert.Equal([IrynaActor], _written);
    }

    // D52-X65 item 5 (board EventStudentActionsPhoneHidden) — a withheld number keeps the row, inert, with the reason (#12944, «контакт приховано: клієнт не дав згоди») and nothing to dial.
    [Fact]
    public void AWithheldNumber_IsAnInertRowThatSaysSo_WithNothingToDial()
    {
        var cut = Draw(new ClassRosterContact(null, true, IrynaActor));

        cut.FindAll("[data-testid=eov-row-open]")[0].Click();

        var hidden = cut.Find("[data-testid=eov-act-call-hidden]");
        Assert.Equal("true", hidden.GetAttribute("aria-disabled"));
        Assert.Contains("contact hidden: the client did not agree", hidden.TextContent);
        Assert.Empty(cut.FindAll("a[href^='tel:']"));
    }

    // No number on the record at all: no call row, rather than a hidden one that would claim there is a number.
    [Fact]
    public void NoNumberAtAll_DrawsNoCallRow()
    {
        var cut = Draw(new ClassRosterContact(null, false, null));

        cut.FindAll("[data-testid=eov-row-open]")[0].Click();

        Assert.Single(cut.FindAll("[data-testid=eov-acts]"));
        Assert.Empty(cut.FindAll("[data-testid=eov-act-call], [data-testid=eov-act-call-hidden]"));
    }

    // D24-K3 — a client the space typed in has no account: no «Написати» in the sheet nor on the row; the membership seat's cancel says its visit returns.
    [Fact]
    public void AClientWithNoAccount_HasNoWrite_AndAMembershipSeatSaysItsVisitReturns()
    {
        var cut = Draw(null);

        Assert.Single(cut.FindAll("[data-testid=eov-write-key]"));   // Iryna's row has one: the control
        cut.FindAll("[data-testid=eov-row-open]")[1].Click();

        Assert.Empty(cut.FindAll("[data-testid=eov-act-write]"));
        Assert.Contains("the visit returns to the membership", cut.Find("[data-testid=eov-act-cancel]").TextContent);
    }

    // D52-X65 — the first tap arms the cancel, the second sends that row.
    [Fact]
    public void Cancel_TakesTwoTaps_AndSendsThatRow()
    {
        var cut = Draw(null);
        cut.FindAll("[data-testid=eov-row-open]")[1].Click();

        cut.Find("[data-testid=eov-act-cancel]").Click();
        Assert.Empty(_cancelled);
        Assert.Contains("Confirm the cancellation", cut.Find("[data-testid=eov-act-cancel]").TextContent);

        cut.Find("[data-testid=eov-act-cancel]").Click();

        Assert.Equal([Typed], _cancelled);
        Assert.Empty(cut.FindAll("[data-testid=eov-acts]"));
    }

    [Fact]
    public void AClassThatHasBegun_OffersNoCancel()
    {
        var cut = Draw(new ClassRosterContact("+380671112233", false, IrynaActor), canCancel: false);

        cut.FindAll("[data-testid=eov-row-open]")[0].Click();

        Assert.Single(cut.FindAll("[data-testid=eov-act-call]"));
        Assert.Empty(cut.FindAll("[data-testid=eov-act-cancel]"));
    }

    // Board EventDesk — «⋯» opens the menu: call and cancel, without the sheet's head or «Написати», which is on the row.
    [Fact]
    public void TheDeskMenu_HasCallAndCancel_WithoutTheHeadOrWrite()
    {
        var cut = Draw(new ClassRosterContact("+380671112233", false, IrynaActor));

        cut.FindAll("[data-testid=eov-more-key]")[0].Click();

        var menu = cut.Find(".eov-acts--menu");
        Assert.NotNull(menu.QuerySelector("[data-testid=eov-act-call]"));
        Assert.NotNull(menu.QuerySelector("[data-testid=eov-act-cancel]"));
        Assert.Null(menu.QuerySelector("[data-testid=eov-act-write]"));
        Assert.Null(menu.QuerySelector(".eov-acts-head"));
        Assert.Equal("true", cut.FindAll("[data-testid=eov-more-key]")[0].GetAttribute("aria-expanded"));
    }

    // EventOwnerBooked — her own booking has the band above; her own row is not acted on.
    [Fact]
    public void HerOwnRow_HasNoActions()
    {
        var cut = Draw(null, ownBooking: Typed.BookingId);

        Assert.Single(cut.FindAll("[data-testid=eov-row-open]"));
        Assert.Contains("Ірина Шевчук", cut.Find("[data-testid=eov-row-open]").TextContent);
    }

    // #12188 layer 4 (D52-X65 item 6; board EventDesk) — the menu of an unpaid seat holds «Відмітити оплату на місці · <the order's sum> · готівка або термінал» between the call and the cancel,
    // never the class price; pressing it sends that row and closes the menu.
    [Fact]
    public void TheDeskMenuOfAnUnpaidSeat_MarksItPaidOnTheSpot_WithWhatItsOrderOwes()
    {
        var cut = Draw(new ClassRosterContact("+380671112233", false, null), rows: [Iryna, Unpaid]);

        cut.FindAll("[data-testid=eov-more-key]")[1].Click();

        var items = cut.FindAll(".eov-acts--menu .eov-act").Select(e => e.GetAttribute("data-testid")).ToList();
        Assert.Equal(["eov-act-call", "eov-act-pay", "eov-act-move", "eov-act-cancel"], items);
        Assert.Contains("150 ₴ · cash or terminal", cut.Find("[data-testid=eov-act-pay]").TextContent.Replace(" ", " "));

        cut.Find("[data-testid=eov-act-pay]").Click();

        Assert.Equal([Unpaid], _paid);
        Assert.Empty(cut.FindAll("[data-testid=eov-acts]"));
    }

    // #11736 — a seat that paid part of its price is offered what it still owes, not the price.
    [Fact]
    public void APartPaidSeat_IsOfferedTheRest()
    {
        var cut = Draw(null, rows: [PartPaid]);

        cut.Find("[data-testid=eov-more-key]").Click();

        Assert.Contains("200 ₴ · cash or terminal", cut.Find("[data-testid=eov-act-pay]").TextContent.Replace(" ", " "));
    }

    // A paid seat and a membership seat owe nothing, an order that names no sum promises none; the phone sheet (EventStudentActions) draws no pay row at all.
    [Fact]
    public void NothingToTake_OrThePhoneSheet_OffersNoPay()
    {
        var cut = Draw(null, rows: [Iryna, Typed, NoDue]);

        for (var i = 0; i < 3; i++)
        {
            cut.FindAll("[data-testid=eov-more-key]")[i].Click();
            Assert.Single(cut.FindAll("[data-testid=eov-acts]"));
            Assert.Empty(cut.FindAll("[data-testid=eov-act-pay]"));
        }

        var phone = Draw(null, rows: [Unpaid]);
        phone.Find("[data-testid=eov-row-open]").Click();

        Assert.Single(phone.FindAll("[data-testid=eov-acts]"));
        Assert.Empty(phone.FindAll("[data-testid=eov-act-pay]"));
    }

    // D52-X69 (#12188; board EventMoveStudent) — «Перенести» on a booked row: for a person with an account it says the person answers, for a client typed in it says it is at once.
    [Fact]
    public void ARowOffersToMove_ForAPersonWithAnAccountTheyAnswer_ForATypedInClientAtOnce()
    {
        var cut = Draw(new ClassRosterContact(null, false, IrynaActor));

        cut.FindAll("[data-testid=eov-row-open]")[0].Click();
        Assert.Contains("the person answers", cut.Find("[data-testid=eov-act-move]").TextContent);
        Assert.Empty(cut.FindAll("[data-testid=eov-act-withdraw-move]"));
        cut.Find("[data-testid=eov-act-move]").Click();
        Assert.Equal([Iryna], _moved);

        cut.FindAll("[data-testid=eov-row-open]")[1].Click();
        Assert.Contains("at once", cut.Find("[data-testid=eov-act-move]").TextContent);
    }

    [Fact]
    public void ARowThatWaitsForAnAnswer_OffersToWithdrawTheProposal_NotToMoveAgain()
    {
        var waiting = Iryna with { TransferProposalId = Guid.NewGuid() };
        var cut = Draw(new ClassRosterContact(null, false, IrynaActor), rows: [waiting]);

        cut.FindAll("[data-testid=eov-row-open]")[0].Click();

        Assert.Empty(cut.FindAll("[data-testid=eov-act-move]"));
        cut.Find("[data-testid=eov-act-withdraw-move]").Click();
        Assert.Equal([waiting], _withdrawn);
        Assert.Empty(_moved);
    }

    [Fact]
    public void WithoutAMoveHandler_NoMoveKeyIsDrawn()
    {
        var cut = Render<EventOwnerView>(p => p
            .Add(c => c.Title, "Вечірня віньяса").Add(c => c.StartUtc, Start).Add(c => c.EndUtc, Start.AddHours(1))
            .Add(c => c.SpaceName, "Простір Дихання").Add(c => c.LeaderName, "Олена Коваль").Add(c => c.YouLead, true)
            .Add(c => c.Roster, Roster(Iryna)).Add(c => c.OnAdd, EventCallback.Empty)
            .Add(c => c.RowActions, true).Add(c => c.CanCancelSeat, true)
            .Add(c => c.LoadContact, _ => Task.FromResult<ClassRosterContact?>(null)));

        cut.FindAll("[data-testid=eov-row-open]")[0].Click();

        Assert.Empty(cut.FindAll("[data-testid=eov-act-move], [data-testid=eov-act-withdraw-move]"));
    }

    // #14060 — the dock under the class holds the CLASS's keys («Розсилка · Змінити · Скасувати»); over a person's sheet they read as the person's. Board EventStudentActions draws none.
    [Fact]
    public async Task APersonsSheet_TakesTheClassKeysAway_AndClosingItBringsThemBack()
    {
        var sheets = Services.GetRequiredService<SheetHostState>();
        sheets.Attach();
        Services.GetRequiredService<ShellDockState>().Enter(new DockContext(EventCallback.Empty, string.Empty, () => { }, string.Empty,
            Keys: [new DockKey("Розсилка", "mail", EventCallback.Empty)]));
        var dock = Render<FlowDock>();
        Assert.Contains("Розсилка", dock.Markup);
        var cut = Draw(null);

        cut.FindAll("[data-testid=eov-row-open]")[0].Click();

        Assert.DoesNotContain("Розсилка", dock.Markup);
        Assert.Empty(dock.FindAll(".dock-wrap"));

        var sheet = Assert.Single(sheets.Entries);
        await cut.InvokeAsync(() => sheet.OnClose());

        Assert.Contains("Розсилка", dock.Markup);
    }
}
