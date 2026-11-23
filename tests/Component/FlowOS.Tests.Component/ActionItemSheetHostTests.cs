using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Notifications.ActionItems;
using Xunit;

namespace FlowOS.Tests.Component;

// #7350 (D14-G3) — which sheet a row of «Потребує дії» opens is ONE answer, used by «Актуальне» and «Події» alike.
public sealed class ActionItemSheetHostTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Now = new(2026, 11, 5, 12, 0, 0, TimeSpan.Zero);

    private static ActionItemRow Row(
        ActionItemType type, ActionItemSubjectKind subject = ActionItemSubjectKind.Slot, Guid? slotId = null, Guid? requestId = null, Guid? tenantId = null) =>
        new(new ActionItemDto(Guid.NewGuid(), type, subject, Guid.NewGuid(), null, Now.AddHours(-1), Now.AddHours(3), ActionItemStatus.Open, null, false, tenantId),
            "Mat Pilates", slotId, null, requestId);

    [Theory]
    [InlineData(ActionItemType.ClassPlace, ActionItemSheetKind.ClassPlace)]
    [InlineData(ActionItemType.MarkAttendance, ActionItemSheetKind.Class)]
    [InlineData(ActionItemType.TakeSeat, ActionItemSheetKind.Class)]
    public void ARowWithAClass_OpensItsSheetOrTheClass(ActionItemType type, ActionItemSheetKind expected)
    {
        Assert.Equal(expected, ActionItemSheets.KindOf(Row(type, slotId: Guid.NewGuid())));
    }

    [Fact]
    public void AnUnpaidBooking_NeedsItsStudio_ToOpenTheUnpaidSheet()
    {
        var withStudio = Row(ActionItemType.PaymentAwaiting, ActionItemSubjectKind.Booking, Guid.NewGuid(), tenantId: Guid.NewGuid());
        var personal = Row(ActionItemType.PaymentAwaiting, ActionItemSubjectKind.Booking, Guid.NewGuid());

        Assert.Equal(ActionItemSheetKind.UnpaidBooking, ActionItemSheets.KindOf(withStudio));
        Assert.Equal(ActionItemSheetKind.Class, ActionItemSheets.KindOf(personal));
    }

    // DEC-422 (D52-V3, board ActualContact) — a request for the person's contacts opens its sheet from the row: the row is a control, with the glyph and verb of an answer, whoever asks (a teacher has no space, so no tenant).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AContactAsk_IsAControlThatOpensItsSheet_WithOrWithoutASpace(bool bySpace)
    {
        var row = Row(ActionItemType.ContactAsk, ActionItemSubjectKind.ContactRequest, tenantId: bySpace ? Guid.NewGuid() : null);

        Assert.Equal(ActionItemSheetKind.ContactAsk, ActionItemSheets.KindOf(row));
        Assert.True(row.IsControl);
        Assert.Equal("Actual.Actions.Verb.Reply", ActionItemPresentation.VerbKey(row.Item));
        Assert.Equal("phone", ActionItemPresentation.Icon(row.Item.Type));
    }

    // D52-V4 (board ActualContact): the one-time contact offer opens its own sheet, is a control, and has no space.
    [Fact]
    public void TheOneTimeContactOffer_IsAControlThatOpensItsSheet_WithNoSpace()
    {
        var row = Row(ActionItemType.ContactOffer, ActionItemSubjectKind.StudentProfile);

        Assert.Equal(ActionItemSheetKind.ContactOffer, ActionItemSheets.KindOf(row));
        Assert.True(row.IsControl);
        Assert.Equal("Actual.Actions.Verb.Show", ActionItemPresentation.VerbKey(row.Item));
        Assert.Equal("phone", ActionItemPresentation.Icon(row.Item.Type));
    }

    // D52-X7c (board ActualContact): the two contact rows read «контакти відкрито» once opened and «відкладено» once the person put them off — and «час минув» once it lapsed.
    [Theory]
    [InlineData(ActionItemType.ContactAsk)]
    [InlineData(ActionItemType.ContactOffer)]
    public void TheContactRows_ReadOpened_PutOff_OrLapsed_InThePastTense(ActionItemType type)
    {
        var item = Row(type, ActionItemSubjectKind.ContactRequest).Item;

        Assert.Equal("MyNotifications.Action.DoneContactOpened", ActionItemPresentation.DoneKey(item with { Status = ActionItemStatus.Done }));
        Assert.Equal("MyNotifications.Action.DoneContactDeferred", ActionItemPresentation.DoneKey(item with { Status = ActionItemStatus.Expired, ClosedBy = ActionItemClosedBy.Person }));
        Assert.Equal("MyNotifications.Action.DoneExpired", ActionItemPresentation.DoneKey(item with { Status = ActionItemStatus.Expired, ClosedBy = ActionItemClosedBy.Event }));
    }

    // Bug #10301 — a refund owed after a cancelled class resolves to a slot through its payment's booking, and used to open that (cancelled) class, which has no refund on it.
    // #10937 H6 (board ActualHostOverpaid) — an over-settled order of a booking leads to its class, and opens the credit sheet, never the class.
    [Fact]
    public void AnOverSettledOrder_OpensTheCreditSheet_EvenThoughItsOrderLeadsToAClass()
    {
        var withStudio = Row(ActionItemType.OverSettled, ActionItemSubjectKind.Order, Guid.NewGuid(), tenantId: Guid.NewGuid());

        Assert.Equal(ActionItemSheetKind.OverSettled, ActionItemSheets.KindOf(withStudio));
        Assert.True(withStudio.IsControl);
        Assert.True((withStudio with { SlotId = null }).IsControl);
    }

    [Fact]
    public void AnOverSettledOrder_IsRecordedWithAVerb_ATone_AndADoneWord_OfItsOwn()
    {
        var item = Row(ActionItemType.OverSettled, ActionItemSubjectKind.Order, null, tenantId: Guid.NewGuid()).Item;

        Assert.Equal("Actual.Actions.Verb.Record", ActionItemPresentation.VerbKey(item));
        Assert.Equal("MyNotifications.Action.DoneRecord", ActionItemPresentation.DoneKey(item));   // D52-T1 (#11005): the action was «Записати», so it is closed as «записано», not «повернено»
        Assert.Equal(ActionItemPresentation.ToneUrgent, ActionItemPresentation.Tone(item, Now));
        Assert.Equal("refund", ActionItemPresentation.Icon(item.Type));
    }

    // #7486 layer 8d (boards MergeDoublePay / DeskMergeDoublePay) — a booking a client merge left paid twice opens its own sheet, never the class and never the plain credit sheet.
    [Fact]
    public void AMergeDoublePaidOrder_OpensItsOwnSheet_EvenThoughItsOrderLeadsToAClass()
    {
        var withStudio = Row(ActionItemType.MergeDoublePaid, ActionItemSubjectKind.Order, Guid.NewGuid(), tenantId: Guid.NewGuid());
        var personal = Row(ActionItemType.MergeDoublePaid, ActionItemSubjectKind.Order, Guid.NewGuid());

        Assert.Equal(ActionItemSheetKind.MergeDoublePaid, ActionItemSheets.KindOf(withStudio));
        Assert.True(withStudio.IsControl);
        Assert.True((withStudio with { SlotId = null }).IsControl);
        Assert.Equal(ActionItemSheetKind.Class, ActionItemSheets.KindOf(personal));
    }

    [Fact]
    public void AMergeDoublePaidOrder_IsDrawnAsMoney_ATone_AndADoneWord_OfItsOwn()
    {
        var item = Row(ActionItemType.MergeDoublePaid, ActionItemSubjectKind.Order, null, tenantId: Guid.NewGuid()).Item;

        Assert.Equal("MyNotifications.Action.DoneRecord", ActionItemPresentation.DoneKey(item));
        Assert.Equal(ActionItemPresentation.ToneUrgent, ActionItemPresentation.Tone(item, Now));
        Assert.Equal("refund", ActionItemPresentation.Icon(item.Type));
    }

    [Fact]
    public void ARefundOwed_OpensTheRefundSheet_EvenThoughItsPaymentLeadsToAClass()
    {
        var withStudio = Row(ActionItemType.RefundOwed, ActionItemSubjectKind.Payment, Guid.NewGuid(), tenantId: Guid.NewGuid());
        var personal = Row(ActionItemType.RefundOwed, ActionItemSubjectKind.Payment, Guid.NewGuid());

        Assert.Equal(ActionItemSheetKind.RefundOwed, ActionItemSheets.KindOf(withStudio));
        Assert.Equal(ActionItemSheetKind.Class, ActionItemSheets.KindOf(personal));
    }

    [Fact]
    public void AnInvitation_OpensTheAnswer_EvenWithoutAClass()
    {
        Assert.Equal(ActionItemSheetKind.ClassInvitation, ActionItemSheets.KindOf(Row(ActionItemType.ClassInvitation, ActionItemSubjectKind.Booking)));
    }

    [Fact]
    public void AHostingRequest_NeedsItsStudio()
    {
        var withStudio = Row(ActionItemType.SlotHostingRequest, ActionItemSubjectKind.SlotHostingRequest, requestId: Guid.NewGuid(), tenantId: Guid.NewGuid());
        var withoutStudio = Row(ActionItemType.SlotHostingRequest, ActionItemSubjectKind.SlotHostingRequest, requestId: Guid.NewGuid());

        Assert.Equal(ActionItemSheetKind.HostingRequest, ActionItemSheets.KindOf(withStudio));
        Assert.Equal(ActionItemSheetKind.None, ActionItemSheets.KindOf(withoutStudio));
    }

    // DEC-255 D21-S3 (#7432): the asked teacher's row opens the answer sheet by its request — and needs the studio the request was made in, which the item's own tenant names.
    [Fact]
    public void ASubstitutionRequest_NeedsItsStudio_AndIsAControl()
    {
        var withStudio = Row(ActionItemType.SubstitutionRequest, ActionItemSubjectKind.SubstitutionRequest, requestId: Guid.NewGuid(), tenantId: Guid.NewGuid());
        var withoutStudio = Row(ActionItemType.SubstitutionRequest, ActionItemSubjectKind.SubstitutionRequest, requestId: Guid.NewGuid());

        Assert.Equal(ActionItemSheetKind.SubstitutionRequest, ActionItemSheets.KindOf(withStudio));
        Assert.True(withStudio.IsControl);
        Assert.Equal(ActionItemSheetKind.None, ActionItemSheets.KindOf(withoutStudio));
    }

    // DEC-255 D21-S1/S4 (#7432): «Потрібна заміна» opens the host's sheet — and only for the studio's own item; without a studio it is the class, as any row with one.
    [Fact]
    public void ALeaderNeeded_OpensTheHostsSheet_NotTheClass()
    {
        var withStudio = Row(ActionItemType.LeaderNeeded, slotId: Guid.NewGuid(), tenantId: Guid.NewGuid());
        var withoutStudio = Row(ActionItemType.LeaderNeeded, slotId: Guid.NewGuid());

        Assert.Equal(ActionItemSheetKind.LeaderNeeded, ActionItemSheets.KindOf(withStudio));
        Assert.Equal(ActionItemSheetKind.Class, ActionItemSheets.KindOf(withoutStudio));
    }

    [Fact]
    public void ARowThatLeadsNowhere_OpensNothing()
    {
        Assert.Equal(ActionItemSheetKind.None, ActionItemSheets.KindOf(Row(ActionItemType.HallRentalRequest, ActionItemSubjectKind.HallRentalRequest)));
    }

    [Fact]
    public void OnlyTheClassPlace_IsADetailPane()
    {
        Assert.True(ActionItemSheets.IsDetail(ActionItemSheetKind.ClassPlace));
        Assert.False(ActionItemSheets.IsDetail(ActionItemSheetKind.UnpaidBooking));
        Assert.False(ActionItemSheets.IsDetail(ActionItemSheetKind.ClassInvitation));
        Assert.False(ActionItemSheets.IsDetail(ActionItemSheetKind.HostingRequest));
    }

    [Fact]
    public void NoRow_RendersNothing()
    {
        var cut = Render<ActionItemSheetHost>(p => p.Add(x => x.Actor, new PlatformActorId(Guid.NewGuid())));

        Assert.Equal(string.Empty, cut.Markup.Trim());
    }

    // The pane gate: the invitation is a sheet OVER the page, so the detail instance — the one inside the master-detail — draws nothing for it.
    [Fact]
    public void ASheetKind_IsNotDrawnInTheDetailPane()
    {
        var cut = Render<ActionItemSheetHost>(p =>
        {
            p.Add(x => x.Actor, new PlatformActorId(Guid.NewGuid()));
            p.Add(x => x.Pane, ActionItemSheetPane.Detail);
            p.Add(x => x.Row, Row(ActionItemType.ClassInvitation, ActionItemSubjectKind.Booking));
        });

        Assert.Equal(string.Empty, cut.Markup.Trim());
    }
}
