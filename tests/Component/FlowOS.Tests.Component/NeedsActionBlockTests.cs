using Microsoft.Extensions.DependencyInjection;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Notifications.ActionItems;
using Microsoft.AspNetCore.Components;

namespace FlowOS.Tests.Component;

public sealed class NeedsActionBlockTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Now = new(2026, 10, 19, 12, 0, 0, TimeSpan.Zero);

    private static ActionItemRow Row(
        ActionItemType type, string? title, DateTimeOffset? startsAt = null, DateTimeOffset? deadline = null, bool forSpace = false,
        Guid? slotId = null) =>
        new(new ActionItemDto(
                Guid.NewGuid(), type, ActionItemSubjectKind.Slot, Guid.NewGuid(), deadline, Now.AddHours(-1), startsAt,
                ActionItemStatus.Open, null, forSpace, null),
            title, slotId);

    private IRenderedComponent<NeedsActionBlock> RenderBlock(IReadOnlyList<ActionItemRow> rows, EventCallback<ActionItemRow>? onOpen = null)
    {
        Services.AddSingleton<TimeProvider>(new FixedClock(Now));
        // #13513: the caption names the day of a pay-by that is not today, so the studio's «today» is the rows' day too.
        Services.AddSingleton(new FlowOS.Web.Scheduling.StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), new FixedClock(Now)));
        return Render<NeedsActionBlock>(p =>
        {
            p.Add(x => x.Rows, rows);
            if (onOpen is { } callback)
                p.Add(x => x.OnOpen, callback);
        });
    }

    // D52-X44 (#13219, board ActualMembershipEnding).
    [Theory]
    [InlineData(1, true, "1 left", "Renew")]
    [InlineData(5, false, "until 12 Dec", "Open")]
    public void AnEndingMembership_IsARow_ThatOpensItsPanel(int left, bool bought, string note, string key)
    {
        var id = Guid.NewGuid();
        var until = new DateTimeOffset(2026, 12, 12, 0, 0, 0, TimeSpan.Zero);
        var row = new FlowOS.Web.Memberships.StudentMembershipView(id, Guid.NewGuid(), "Простір", "Абонемент", left, 8, false, "Active", until.AddDays(-30), until,
            IsCurrent: true, IsExpiring: true, HasLapsed: false, NotStarted: false, IsPaused: false, IsFinished: false, PlanId: bought ? Guid.NewGuid() : null);
        Services.AddSingleton<TimeProvider>(new FixedClock(Now));

        var cut = Render<NeedsActionBlock>(p => p.Add(x => x.Rows, []).Add(x => x.EndingRows, [row]));

        var link = cut.Find("[data-testid=membership-ending-row] a");
        Assert.Equal("/me/memberships?membership=" + id, link.GetAttribute("href"));
        Assert.Equal(note, link.QuerySelector(".na-name")!.TextContent.Trim());
        Assert.Equal(key, link.QuerySelector(".na-pill")!.TextContent.Trim());
        Assert.Equal("1", cut.Find(".na-count").TextContent.Trim());
    }

    // D52-X94 (#12891, board ActualSeekRequest): «Ірина Мороз · запит» says on a second line where it was addressed; a row that could not read the addressee draws no second line.
    [Theory]
    [InlineData("to you", "to you")]
    [InlineData("to Flow Studio", "to Flow Studio")]
    [InlineData(null, null)]
    public void ASessionRequestRow_SaysWhereItWasAddressed_OnASecondLine(string? addressee, string? expected)
    {
        var row = Row(ActionItemType.SessionRequest, "Ірина Мороз · запит") with { WhenText = "вт, чт", Note = addressee };

        var cut = RenderBlock([row]);

        var caption = cut.FindAll(".na-caption").SingleOrDefault();
        Assert.Equal(expected, caption?.TextContent);
        Assert.Equal("Ірина Мороз · запит", cut.Find(".na-name").TextContent);
        Assert.Equal("вт, чт", cut.Find(".na-when").TextContent);
    }

    // D52-P11 (#10630, board ActualProfileTodo): «Профіль · 3 з 5 · Заповнити», one row per role, counted in the title; a teacher's and a space's row name the role.
    [Fact]
    public void ProfileRows_AreDrawnPerRole_CountedInTheTitle_AndOpenTheirChecklist()
    {
        var actor = Guid.NewGuid();
        var tenant = Guid.NewGuid();
        Services.AddSingleton<TimeProvider>(new FixedClock(Now));
        var cut = Render<NeedsActionBlock>(p => p
            .Add(x => x.Rows, [])
            .Add(x => x.ProfileRows, [
                new FlowOS.Web.Profile.ProfileReminder(FlowOS.Web.Profile.ProfileReminderRole.Student, 3, 5, actor),
                new FlowOS.Web.Profile.ProfileReminder(FlowOS.Web.Profile.ProfileReminderRole.Teacher, 4, 6, actor),
                new FlowOS.Web.Profile.ProfileReminder(FlowOS.Web.Profile.ProfileReminderRole.Space, 3, 8, tenant, "Простір Дихання"),
            ]));

        Assert.Empty(cut.FindAll(".na-empty"));
        Assert.Equal("3", cut.Find(".na-count").TextContent);
        var rows = cut.FindAll("[data-testid=profile-todo-row]");
        Assert.Equal(["Student", "Teacher", "Space"], rows.Select(r => r.GetAttribute("data-role")));
        Assert.All(rows, r => Assert.Equal("Profile", r.QuerySelector(".na-name")!.TextContent));
        Assert.All(rows, r => Assert.Equal("Fill in", r.QuerySelector(".na-pill")!.TextContent));
        Assert.Equal(["3 of 5", "4 of 6 · Teaching", "3 of 8 · Простір Дихання"], rows.Select(r => r.QuerySelector(".na-note")!.TextContent));
        Assert.Equal("/settings?place=learn&open=profile&from=actual", rows[0].QuerySelector("a.na-row")!.GetAttribute("href"));
        Assert.Equal("/settings?place=teach&open=visibility&from=actual", rows[1].QuerySelector("a.na-row")!.GetAttribute("href"));
    }

    // D52-X66c (#12216, board ActualProLimit80): «80% · 16 з 20 · онлайн-оплат · Тариф», and at the limit «Вичерпано · 20 з 20», each counted in the title.
    [Fact]
    public void LimitRows_AreDrawnAt80AndAtTheLimit_CountedInTheTitle_AndOpenTheTariff()
    {
        Services.AddSingleton<TimeProvider>(new FixedClock(Now));
        var subject = FlowOS.Web.Payments.PaymentsSubject.Studio(Guid.NewGuid());
        var cut = Render<NeedsActionBlock>(p => p
            .Add(x => x.Rows, [])
            .Add(x => x.LimitRows, [
                new FlowOS.Web.Payments.OnlinePaymentLimitReminder(subject, 16, 20, false, "/settings/plans"),
                new FlowOS.Web.Payments.OnlinePaymentLimitReminder(subject, 22, 20, true, "/settings/plans"),
            ]));

        Assert.Empty(cut.FindAll(".na-empty"));
        Assert.Equal("2", cut.Find(".na-count").TextContent);
        var rows = cut.FindAll("[data-testid=online-limit-row]");
        Assert.Equal(["near", "reached"], rows.Select(r => r.GetAttribute("data-limit-state")));
        Assert.Equal(["80%", "100%"], rows.Select(r => r.QuerySelector(".na-glyph")!.TextContent));
        Assert.Equal(["16 of 20", "Used up"], rows.Select(r => r.QuerySelector(".na-when")!.TextContent));
        Assert.Equal(["online payments", "22 of 20"], rows.Select(r => r.QuerySelector(".na-name")!.TextContent));
        Assert.All(rows, r => Assert.Equal("Plan", r.QuerySelector(".na-pill")!.TextContent));
        Assert.All(rows, r => Assert.Equal("/settings/plans", r.QuerySelector("a.na-row")!.GetAttribute("href")));
    }

    // #12093 (board ActualProNoCard): «Картки для Pro немає · додати до 14 січня · Тариф», counted in the title.
    [Fact]
    public void TheCardMissingRow_SaysUntilWhen_IsCounted_AndOpensTheSubscription()
    {
        Services.AddSingleton<TimeProvider>(new FixedClock(Now));
        var cut = Render<NeedsActionBlock>(p => p
            .Add(x => x.Rows, [])
            .Add(x => x.CardMissing, new FlowOS.Web.Billing.ProCardMissingRow(
                new DateTimeOffset(2027, 1, 14, 8, 0, 0, TimeSpan.Zero), "/admin/settings?active=subscription")));

        Assert.Empty(cut.FindAll(".na-empty"));
        Assert.Equal("1", cut.Find(".na-count").TextContent);
        var row = cut.Find("[data-testid=pro-card-missing-row]");
        Assert.Equal("There is no card for Pro", row.QuerySelector(".na-name")!.TextContent);
        Assert.Equal("add one by 14 January", row.QuerySelector(".na-caption")!.TextContent);
        Assert.Equal("Plan", row.QuerySelector(".na-pill")!.TextContent);
        Assert.Equal("/admin/settings?active=subscription", row.QuerySelector("a.na-row")!.GetAttribute("href"));
    }

    [Fact]
    public void ProfileRows_AddToTheActionRows_InTheCount()
    {
        Services.AddSingleton<TimeProvider>(new FixedClock(Now));
        var cut = Render<NeedsActionBlock>(p => p
            .Add(x => x.Rows, [Row(ActionItemType.PaymentAwaiting, "Mat Pilates", startsAt: Now.AddHours(2))])
            .Add(x => x.ProfileRows, [new FlowOS.Web.Profile.ProfileReminder(FlowOS.Web.Profile.ProfileReminderRole.Student, 2, 5, Guid.NewGuid())]));

        Assert.Equal("2", cut.Find(".na-count").TextContent);
        Assert.Single(cut.FindAll("[data-testid=profile-todo-row]"));
    }

    // D20-T1 (#12046, board ActualReflect): «вчора 19:00 · Вечірня віньяса · як пройшло? · Відповісти», counted in the title, the press hands the item to the page.
    [Fact]
    public void ReflectionRows_ReadWhenAndTitle_CountInTheTitle_AndThePressHandsTheItemToThePage()
    {
        var startedUtc = StudioClock.FromWallClock(StudioClock.Today.AddDays(-1).AddHours(19));
        var item = new FlowOS.Web.Feed.TrustReflectionFeedItem(Guid.NewGuid(), Guid.NewGuid(), "Вечірня віньяса", "Студія", startedUtc.AddHours(1), ClassStartsAt: startedUtc);
        FlowOS.Web.Feed.TrustReflectionFeedItem? pressed = null;
        var cut = Render<NeedsActionBlock>(p => p
            .Add(x => x.Rows, [Row(ActionItemType.PaymentAwaiting, "Mat Pilates", startsAt: Now.AddHours(2))])
            .Add(x => x.ReflectionRows, [item])
            .Add(x => x.OnReflect, (FlowOS.Web.Feed.TrustReflectionFeedItem r) => pressed = r));

        Assert.Equal("2", cut.Find(".na-count").TextContent);
        var row = cut.Find("[data-testid=reflection-todo-row]");
        Assert.Equal("yesterday 19:00", row.QuerySelector(".na-when")!.TextContent);
        Assert.Equal("Вечірня віньяса · how was it?", row.QuerySelector(".na-name")!.TextContent);
        Assert.Equal("Reply", row.QuerySelector(".na-pill")!.TextContent);

        row.QuerySelector("button.na-row")!.Click();

        Assert.Same(item, pressed);
    }

    [Fact]
    public void AReflectionRowAlone_IsNotTheEmptyState()
    {
        var cut = Render<NeedsActionBlock>(p => p
            .Add(x => x.Rows, [])
            .Add(x => x.ReflectionRows, [new FlowOS.Web.Feed.TrustReflectionFeedItem(Guid.NewGuid(), Guid.NewGuid(), "Хатха", "Студія", StudioClock.FromWallClock(StudioClock.Today.AddHours(8)))]));

        Assert.Empty(cut.FindAll(".na-empty"));
        Assert.Equal("1", cut.Find(".na-count").TextContent);
        Assert.Equal("08:00", cut.Find("[data-testid=reflection-todo-row] .na-when").TextContent);
    }

    [Fact]
    public void NoRows_FoldsToOneEmptyRow_AndNoList()
    {
        var cut = RenderBlock([]);

        Assert.Contains("All important things are done", cut.Find(".na-empty").TextContent);
        Assert.Empty(cut.FindAll(".na-list"));
        Assert.Empty(cut.FindAll(".na-title"));
    }

    // Board ActualDone: the tick sits INSIDE the circle (one element, one icon) — not a bare icon beside the words.
    [Fact]
    public void NoRows_TheTickIsOneIconInsideTheCircle()
    {
        var cut = RenderBlock([]);

        var circle = cut.Find(".na-empty .na-empty-ico");
        Assert.Single(circle.QuerySelectorAll("svg"));
        Assert.Single(cut.FindAll(".na-empty svg"));
    }

    // Owner 2026-10-21: «✓ ✓ …» — the row draws its own check icon, so the Ukrainian string must not carry a second one.
    [Fact]
    public void NoRows_TheUkrainianLineCarriesNoTickOfItsOwn_TheIconIsTheOnlyOne()
    {
        var before = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo("uk");
        try
        {
            var cut = RenderBlock([]);

            Assert.Equal("Усі важливі справи зроблено", cut.Find(".na-empty > span:not(.na-empty-ico)").TextContent.Trim());
            Assert.DoesNotContain("✓", cut.Find(".na-empty").TextContent);
            Assert.Single(cut.FindAll(".na-empty svg, .na-empty .flow-icon, .na-empty [class*='icon']"));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = before;
        }
    }

    [Fact]
    public void Rows_ShowTheCountInTheTitle_OneRowPerAction()
    {
        var cut = RenderBlock([
            Row(ActionItemType.MarkAttendance, "Ранкова хатха", startsAt: Now.AddHours(-3)),
            Row(ActionItemType.TakeSeat, "Mat Pilates", startsAt: Now.AddDays(1)),
        ]);

        Assert.Equal("2", cut.Find(".na-title .na-count").TextContent.Trim());
        Assert.Equal(2, cut.FindAll(".na-row").Count);
    }

    [Fact]
    public void Row_CarriesTheClassNameAndTheVerbAsPill_AndNoSecondLine()
    {
        var cut = RenderBlock([Row(ActionItemType.MarkAttendance, "Ранкова хатха", startsAt: Now.AddHours(-3))]);

        var row = cut.Find(".na-row");
        Assert.Equal("Ранкова хатха", row.QuerySelector(".na-name")!.TextContent);
        Assert.Equal("Mark", row.QuerySelector(".na-pill")!.TextContent);
        Assert.Single(row.QuerySelectorAll(".na-what"));
    }

    // #11758 (board ActualTeacherMoney) — a refund of money that is not a class: «Леся К.  350 ₴» on one line and the key, with no time and no second line.
    [Fact]
    public void ARefundThatIsNotAClasses_ShowsWhoAndHowMuchOnOneLine()
    {
        var cut = RenderBlock([Row(ActionItemType.RefundOwed, "Леся К.") with { RefundKopecks = 35000 }]);

        var row = cut.Find(".na-row");
        Assert.Equal("Леся К.", row.QuerySelector(".na-name--payer")!.TextContent);
        Assert.Equal("350 ₴", row.QuerySelector(".na-figure")!.TextContent.Replace('\u00A0', ' ').Replace('\u202F', ' '));
        Assert.Null(row.QuerySelector(".na-when"));
        Assert.Null(row.QuerySelector(".na-caption"));
    }

    // #11760 (board ActualTeacherMoney): the refund row has a terracotta ring with «↩», not a neutral disc with the card-return icon.
    [Fact]
    public void ARefundOwedRow_HasATerracottaRingWithTheReturnGlyph()
    {
        var cut = RenderBlock([Row(ActionItemType.RefundOwed, "Леся К.") with { RefundKopecks = 35000 }]);

        Assert.Equal("↩", cut.Find(".na-disc .na-glyph").TextContent);
        Assert.Empty(cut.FindAll(".na-disc svg"));
        Assert.Contains("na-disc--urgent", cut.Find(".na-disc").ClassName);
    }

    // The tone is scoped to the block: «Сповіщення» reads the shared `ActionItemPresentation.Tone`, and a refund owed there stays as it was.
    [Fact]
    public void TheSharedTone_OfARefundOwed_IsStillNeutral_SoTheNotificationsPageDoesNotMove()
    {
        var item = Row(ActionItemType.RefundOwed, "Леся К.").Item;

        Assert.Equal(ActionItemPresentation.ToneNeutral, ActionItemPresentation.Tone(item, Now));
    }

    // #10937 H6 (board ActualHostOverpaid) — «Вечірня віньяса» with the time of the class, «Оксана Т. · переплата 300 ₴» as the caption, the pill «Record» — and no deadline anywhere.
    [Fact]
    public void AnOverSettledOrder_ShowsTheClassTime_WhoOverpaidAndBy_AndRecord()
    {
        var row = Row(ActionItemType.OverSettled, "Вечірня віньяса", startsAt: Now.AddHours(5), slotId: Guid.NewGuid()) with { PayerName = "Оксана Т.", OverpaidKopecks = 30000 };

        var cut = RenderBlock([row]);

        Assert.Contains("Оксана Т. · overpaid 300 ₴", cut.Find(".na-caption").TextContent);
        Assert.Equal("Record", cut.Find(".na-pill").TextContent);
        Assert.Equal("₴", cut.Find(".na-glyph").TextContent);
        Assert.Contains("na-disc--urgent", cut.Find(".na-disc").ClassName);
        Assert.Equal("Вечірня віньяса", cut.Find(".na-name").TextContent);
    }

    // The order no longer holds an excess when the row is read (refund recorded, item not closed yet): the row keeps its verb and says no amount it does not owe.
    [Fact]
    public void AnOverSettledOrder_WithoutAnAmount_HasNoCaption()
    {
        var cut = RenderBlock([Row(ActionItemType.OverSettled, "Вечірня віньяса", startsAt: Now.AddHours(5), slotId: Guid.NewGuid())]);

        Assert.Empty(cut.FindAll(".na-caption"));
    }

    // Bug #9021 (board ActualHostUnpaid, D52-R16) — an unpaid booking reads as what it is: the ₴ disc, the time of the CLASS first, «who · not paid, by HH:mm» as the caption, the pill «Remind».
    [Fact]
    public void AnUnpaidBooking_ShowsTheClassTime_TheCaptionWithThePayerAndTheDeadline_AndRemind()
    {
        var classStart = Now.AddHours(3);
        var row = Row(ActionItemType.PaymentAwaiting, "Хатха для початківців", startsAt: classStart, deadline: Now.AddHours(2), slotId: Guid.NewGuid()) with { PayerName = "Ірина Ш." };
        var cut = RenderBlock([row]);

        Assert.Equal("₴", cut.Find(".na-disc .na-glyph").TextContent);
        Assert.Empty(cut.FindAll(".na-disc svg"));
        Assert.EndsWith("18:00", cut.Find(".na-when").TextContent);   // the studio zone: Kyiv, UTC+3 on that date; another day carries its weekday
        Assert.Equal("Хатха для початківців", cut.Find(".na-name").TextContent);
        Assert.Equal("Ірина Ш. · not paid, by\u00a017:00", cut.Find(".na-caption").TextContent);
        Assert.Equal("Remind", cut.Find(".na-pill").TextContent);
    }

    // #13513 (board ActualHostUnpaidLater): a pay-by on another day names it.
    [Fact]
    public void AnUnpaidBooking_DueOnAnotherDay_NamesTheDayBeforeTheTime()
    {
        var row = Row(ActionItemType.PaymentAwaiting, "Хатха", startsAt: Now.AddDays(3), deadline: Now.AddDays(1), slotId: Guid.NewGuid()) with { PayerName = "Ірина Ш." };

        Assert.Equal("Ірина Ш. · not paid, by\u00a0Tue 15:00", RenderBlock([row]).Find(".na-caption").TextContent);
    }

    // Board ActualRent (#11654): the row is ONE line — the time and the title «Ірина К. · оренда» — with no second line under it.
    [Fact]
    public void AHallRentalRequest_IsOneLine_TheTimeAndItsTitle_WithNoCaption()
    {
        var item = new ActionItemDto(
            Guid.NewGuid(), ActionItemType.HallRentalRequest, ActionItemSubjectKind.HallRentalRequest, Guid.NewGuid(), null, Now.AddHours(-1), Now.AddHours(3),
            ActionItemStatus.Open, null, true, null);
        var cut = RenderBlock([new ActionItemRow(item, "Ірина К. · оренда", null)]);

        Assert.Equal("Ірина К. · оренда", cut.Find(".na-name").TextContent);
        Assert.Empty(cut.FindAll(".na-caption"));
    }

    // #11783 (board ActualTeacherMoneyPartly) — a seat that has paid part of its price says what is still owed instead of «not paid»; with no part paid the row stays as it was.
    [Fact]
    public void APartlyPaidBooking_SaysPartlyAndWhatIsLeft_WithTheDeadline_AndWithout()
    {
        var withDeadline = Row(ActionItemType.PaymentAwaiting, "Хатха для початківців", startsAt: Now.AddHours(3), deadline: Now.AddHours(2), slotId: Guid.NewGuid()) with
        {
            PayerName = "Ірина Ш.",
            OwedKopecks = 20000,
            OrderAmountKopecks = 30000,
        };
        var withoutDeadline = Row(ActionItemType.PaymentAwaiting, "Хатха", startsAt: Now.AddHours(3), slotId: Guid.NewGuid()) with { OwedKopecks = 20000, OrderAmountKopecks = 30000 };

        var cut = RenderBlock([withDeadline, withoutDeadline]);
        var captions = cut.FindAll(".na-caption").Select(e => e.TextContent).ToList();

        Assert.Equal("Ірина Ш. · partly paid, 200 ₴ left, by\u00a017:00", captions[0]);
        Assert.Equal("partly paid, 200 ₴ left", captions[1]);
    }

    [Fact]
    public void AnUnpaidBooking_ThatHasPaidNothing_StillSaysNotPaid_EvenWithTheOwedSum()
    {
        var row = Row(ActionItemType.PaymentAwaiting, "Хатха", startsAt: Now.AddHours(3), slotId: Guid.NewGuid()) with { OwedKopecks = 30000 };

        Assert.Equal("not paid", RenderBlock([row]).Find(".na-caption").TextContent);
    }

    [Fact]
    public void AnUnpaidBooking_WithoutADeadlineOrAPayer_SaysOnlyThatItIsNotPaid()
    {
        var cut = RenderBlock([Row(ActionItemType.PaymentAwaiting, "Хатха", startsAt: Now.AddHours(3), slotId: Guid.NewGuid())]);

        Assert.Equal("not paid", cut.Find(".na-caption").TextContent);
    }

    [Fact]
    public void Row_WithoutATitle_ShowsTheVerbAlone()
    {
        var cut = RenderBlock([Row(ActionItemType.PaymentAwaiting, null, deadline: Now.AddDays(3))]);

        Assert.Empty(cut.FindAll(".na-name"));
        Assert.Equal("Remind", cut.Find(".na-pill").TextContent);
    }

    [Theory]
    [InlineData(ActionItemType.JoinOnline, false, "Join")]
    [InlineData(ActionItemType.JoinOnline, true, "Open")]
    [InlineData(ActionItemType.TakeSeat, false, "Take the seat")]
    [InlineData(ActionItemType.HallRentalRequest, true, "Confirm")]
    public void Verb_FollowsTheTypeAndWhoHoldsIt(ActionItemType type, bool forSpace, string verb)
    {
        var cut = RenderBlock([Row(type, "Клас", startsAt: Now.AddHours(1), forSpace: forSpace)]);

        Assert.Equal(verb, cut.Find(".na-pill").TextContent);
    }

    [Fact]
    public void Tone_IsOfferForASeat_UrgentWithinADayOfTheDeadline_NeutralOtherwise()
    {
        var cut = RenderBlock([
            Row(ActionItemType.TakeSeat, "A", startsAt: Now.AddDays(2)),
            Row(ActionItemType.PaymentAwaiting, "B", deadline: Now.AddHours(5)),
            Row(ActionItemType.PaymentAwaiting, "C", deadline: Now.AddDays(5)),
        ]);

        var discs = cut.FindAll(".na-disc").Select(d => d.ClassList.Single(c => c.StartsWith("na-disc--"))).ToArray();
        Assert.Equal(["na-disc--offer", "na-disc--urgent", "na-disc--neutral"], discs);
    }

    // #10143 (boards Actual, ActualMovedPending): a class that ended unmarked and a class moved after an alarm are terracotta whatever their deadline.
    [Theory]
    [InlineData(ActionItemType.MarkAttendance)]
    [InlineData(ActionItemType.MovedClass)]
    public void AClassToMarkAndAMovedClass_AreUrgent_WithNoDeadline(ActionItemType type)
    {
        var cut = RenderBlock([Row(type, "Клас", startsAt: Now.AddDays(3))]);

        Assert.Contains("na-disc--urgent", cut.Find(".na-disc").ClassName);
    }

    // «Додайте адресу заняття» (INV-SCH-020, #8950; board ActualClassPlace): the place-mark circle, the class and the pill «Вказати адресу», urgent as the board draws it even
    // with the class days away; a control, because it opens the sheet that asks for the address.
    [Fact]
    public void AClassPlaceRow_DrawsThePlaceMark_SaysAddTheAddress_AndIsUrgentEvenDaysAhead()
    {
        var slot = Guid.NewGuid();
        var cut = RenderBlock([Row(ActionItemType.ClassPlace, "Хатха-йога", startsAt: Now.AddDays(3), deadline: Now.AddDays(3).AddHours(1), slotId: slot)]);

        var row = cut.Find("[data-action-type='ClassPlace']");
        Assert.Equal("BUTTON", row.TagName);
        Assert.Contains("Add the address", row.QuerySelector(".na-pill")!.TextContent);
        Assert.Contains("Хатха-йога", row.QuerySelector(".na-name")!.TextContent);
        Assert.Contains("na-disc--urgent", row.QuerySelector(".na-disc")!.ClassName);
        Assert.NotEmpty(row.QuerySelector(".na-disc")!.QuerySelectorAll("svg"));
    }

    [Fact]
    public void PressingARow_HandsThatRowToTheCaller()
    {
        ActionItemRow? opened = null;
        var row = Row(ActionItemType.MarkAttendance, "Ранкова хатха", startsAt: Now.AddHours(-3), slotId: Guid.NewGuid());
        var cut = RenderBlock([row], EventCallback.Factory.Create<ActionItemRow>(this, r => opened = r));

        cut.Find(".na-row").Click();

        Assert.Same(row, opened);
    }

    [Fact]
    public void EveryRow_IsAButton_WithAnAccessibleSection()
    {
        var cut = RenderBlock([Row(ActionItemType.MarkAttendance, "Ранкова хатха", startsAt: Now.AddHours(-3), slotId: Guid.NewGuid())]);

        Assert.Equal("button", cut.Find(".na-row").TagName.ToLowerInvariant());
        Assert.Equal("na-title", cut.Find("section.na").GetAttribute("aria-labelledby"));
    }

    [Fact]
    public void RowWithNoClassToOpen_IsNotAControl()
    {
        var cut = RenderBlock([Row(ActionItemType.PaymentAwaiting, null, deadline: Now.AddDays(3))]);

        var row = cut.Find(".na-row");
        Assert.Equal("div", row.TagName.ToLowerInvariant());
        Assert.Contains("na-row--static", row.ClassList);
        Assert.Empty(cut.FindAll("button.na-row"));
    }

    // #7431 S6d — a hosting request names no class, yet its row IS a control: it opens the studio's sheet «Підтвердити / Відхилити». The verb is «Confirm».
    [Fact]
    public void AHostingRequestRow_IsAControl_AndSaysConfirm()
    {
        var requestId = Guid.NewGuid();
        var row = new ActionItemRow(
            new ActionItemDto(Guid.NewGuid(), ActionItemType.SlotHostingRequest, ActionItemSubjectKind.SlotHostingRequest, requestId, null, Now.AddHours(-1), Now.AddDays(2),
                ActionItemStatus.Open, null, ForSpace: true, TenantId: Guid.NewGuid()),
            "Вечірня віньяса", null, RequestId: requestId);
        ActionItemRow? opened = null;

        var cut = RenderBlock([row], EventCallback.Factory.Create<ActionItemRow>(this, r => opened = r));

        var button = cut.Find("button.na-row");
        Assert.Contains("Confirm", cut.Find(".na-pill").TextContent);
        button.Click();
        Assert.Equal(requestId, opened!.RequestId);
    }

    // DEC-257 (#9859, board ActualAccessInvite): «Доступ · <простір>» has no class and no request, yet it is a control — the sheet it opens reads the item's own space. With NO space on the item it has nothing to
    // open and stays static (the next test).
    private static ActionItemRow SpaceInvitation(Guid? space) => new(new ActionItemDto(
        Guid.NewGuid(), ActionItemType.SpaceAccessInvitation, ActionItemSubjectKind.SpaceMember, Guid.NewGuid(), null, Now.AddHours(-1), null,
        ActionItemStatus.Open, null, false, space), "Доступ · Простір Дихання", null);

    [Fact]
    public void AnInvitationToAdministerASpace_IsAControl_AndOpensItsRow()
    {
        ActionItemRow? opened = null;

        var cut = RenderBlock([SpaceInvitation(Guid.NewGuid())], EventCallback.Factory.Create<ActionItemRow>(this, r => opened = r));
        cut.Find("button.na-row").Click();

        Assert.Equal(ActionItemType.SpaceAccessInvitation, opened!.Item.Type);
    }

    [Fact]
    public void AnInvitationWithNoSpace_HasNothingToOpen_AndStaysStatic()
    {
        var cut = RenderBlock([SpaceInvitation(null)]);

        Assert.Empty(cut.FindAll("button.na-row"));
        Assert.Single(cut.FindAll(".na-row--static"));
    }

    [Fact]
    public void ARowWithNeitherAClassNorARequest_StaysStatic()
    {
        var cut = RenderBlock([Row(ActionItemType.HallRentalRequest, "Зал", startsAt: Now.AddDays(1))]);

        Assert.Empty(cut.FindAll("button.na-row"));
        Assert.Single(cut.FindAll(".na-row--static"));
    }

    // Boards ActualAlarmUnended / DeskActualAlarmUnended: the ring with the bell, «Відбій не надійшов» with no time, the pill «Завершити тривогу»; the row is a control and presses through OnOpen.
    [Fact]
    public void AnUnendedAlarm_IsATerracottaControl_WithNoTime_AndThePillThatEndsIt()
    {
        var space = Guid.NewGuid();
        var row = new ActionItemRow(
            new ActionItemDto(Guid.NewGuid(), ActionItemType.AlarmUnended, ActionItemSubjectKind.Space, space, null, Now.AddHours(-1), null, ActionItemStatus.Open, null, true, space),
            "No all-clear received", null);
        ActionItemRow? pressed = null;
        var cut = RenderBlock([row], EventCallback.Factory.Create<ActionItemRow>(this, r => pressed = r));

        var button = cut.Find("button.na-row[data-action-type=AlarmUnended]");
        Assert.Contains("na-disc--urgent", cut.Find(".na-disc").ClassName);
        Assert.DoesNotContain(cut.FindAll(".na-when"), w => w.TextContent.Length > 0);
        Assert.Contains("No all-clear received", button.TextContent);
        Assert.Contains("End the alarm", cut.Find(".na-pill").TextContent);
        Assert.Equal(ActionItemSheetKind.AlarmUnended, ActionItemSheets.KindOf(row));

        button.Click();

        Assert.Same(row, pressed);
    }

    // #10558 (board ActualAlarmUnended): an item with no time and no deadline has no «when» span, and its title wraps whole.
    [Fact]
    public void AnItemWithoutATime_HasNoWhenSpan_AndItsTitleIsNotCut()
    {
        var cut = RenderBlock([Row(ActionItemType.AlarmUnended, "Відбій не надійшов")]);

        Assert.Empty(cut.FindAll(".na-when"));
        Assert.Contains("na-name--whole", cut.Find(".na-name").ClassName);
    }

    // #10559 / #10636 (board DeskActualAlarmUnended): the row says which space is in an alarm and since when — the start the alarm state reports, not the item's deadline.
    [Fact]
    public void AnUnendedAlarm_SaysTheSpaceAndTheTimeTheAlarmBegan()
    {
        var began = new DateTimeOffset(2026, 10, 19, 15, 50, 0, TimeSpan.Zero);
        var row = Row(ActionItemType.AlarmUnended, "Відбій не надійшов") with { Note = "Простір Дихання", AlarmSince = began };
        var cut = RenderBlock([row]);

        var note = cut.Find(".na-note").TextContent;
        Assert.Contains("Простір Дихання", note);
        Assert.Matches(@"\d{2}:\d{2}", note);
        Assert.Contains("na-name--lead", cut.Find(".na-name").ClassName);
    }

    [Fact]
    public void AnUnendedAlarmWhoseStartIsUnknown_SaysTheSpaceAlone_AndNeverAGuessedTime()
    {
        var deadline = new DateTimeOffset(2026, 10, 19, 15, 50, 0, TimeSpan.Zero);
        var row = Row(ActionItemType.AlarmUnended, "Відбій не надійшов", deadline: deadline) with { Note = "Простір Дихання" };
        var cut = RenderBlock([row]);

        Assert.Equal("Простір Дихання", cut.Find(".na-note").TextContent.Trim());
    }

    // #12375 (board SpaceSeekTeacherSheet) — «Звукотерапія  Простір Дихання шукає»: both on the phone's one line, the discipline in the place of the time, even when the item carries a deadline.
    [Fact]
    public void ASpaceLookingForATeacher_SaysTheDisciplineThenWhoLooks()
    {
        var row = Row(ActionItemType.TeacherSeekRequest, "Звукотерапія", deadline: Now.AddDays(3)) with { Note = "Простір Дихання шукає" };
        var cut = RenderBlock([row]);

        Assert.Equal("Звукотерапія", cut.Find(".na-when").TextContent.Trim());
        Assert.Equal("Простір Дихання шукає", cut.Find(".na-name").TextContent.Trim());
        Assert.Empty(cut.FindAll(".na-note"));
        Assert.Contains("na-disc--limit", cut.Find(".na-disc").ClassName);
    }

    // ── #10677 layer 2b (boards ActualPushTodo, ActualPushIos) — a row of THIS device: notifications are not on yet ──────────────────────────────────────

    private IRenderedComponent<NeedsActionBlock> RenderWithPush(string state, bool hidden = false, params ActionItemRow[] rows)
    {
        JSInterop.Setup<string>("flowosPushState").SetResult(state);
        JSInterop.Setup<bool>("flowosPushTodoHidden").SetResult(hidden);
        JSInterop.Setup<bool>("flowosPushTodoHidden", true).SetResult(true);
        return RenderBlock(rows);
    }

    [Fact]
    public void NotDecided_TheRowIsShown_AndCountsAsOneAction_InPlaceOfTheEmptyLine()
    {
        var cut = RenderWithPush("default");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=push-todo-row]")));
        Assert.Equal("1", cut.Find(".na-count").TextContent.Trim());
        Assert.Empty(cut.FindAll(".na-empty"));
        Assert.Contains("Turn on", cut.Find("[data-testid=push-todo-row] .na-pill").TextContent, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("granted")]
    [InlineData("denied")]
    [InlineData("unsupported")]
    public void WhenThereIsNothingToAsk_NoRowIsShown_AndTheEmptyLineStays(string state)
    {
        var cut = RenderWithPush(state);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".na-empty")));
        Assert.Empty(cut.FindAll("[data-testid=push-todo-row]"));
    }

    [Fact]
    public void HiddenForGoodOnThisDevice_TheRowIsNotShown()
    {
        var cut = RenderWithPush("default", hidden: true);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".na-empty")));
        Assert.Empty(cut.FindAll("[data-testid=push-todo-row]"));
    }

    [Fact]
    public void TheTap_IsTheGestureThatAsksForThePermission()
    {
        JSInterop.Setup<string>("flowosRequestPushPermission").SetResult("granted");
        var cut = RenderWithPush("default");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=push-todo-row]")));

        cut.Find("[data-testid=push-todo-row] button").Click();

        JSInterop.VerifyInvoke("flowosRequestPushPermission", calledTimes: 1);
    }

    [Fact]
    public void OnAnIphoneTab_TheTapOpensTheHowTo_AndAsksForNothing()
    {
        var cut = RenderWithPush("ios-tab");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=push-todo-row]")));

        cut.Find("[data-testid=push-todo-row] button").Click();

        cut.WaitForAssertion(() => Assert.Contains("How to turn on notifications", cut.Markup));
        Assert.DoesNotContain(JSInterop.Invocations, i => i.Identifier == "flowosRequestPushPermission");
    }

    [Fact]
    public void ASwipeSideways_HidesTheRowForGood_AndRemembersIt()
    {
        var cut = RenderWithPush("default");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=push-todo-row]")));
        var row = cut.Find("[data-testid=push-todo-row]");

        row.TouchStart(new Microsoft.AspNetCore.Components.Web.TouchEventArgs { ChangedTouches = [new Microsoft.AspNetCore.Components.Web.TouchPoint { ClientX = 300 }] });
        row.TouchEnd(new Microsoft.AspNetCore.Components.Web.TouchEventArgs { ChangedTouches = [new Microsoft.AspNetCore.Components.Web.TouchPoint { ClientX = 120 }] });

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid=push-todo-row]")));
        Assert.Contains(JSInterop.Invocations, i => i.Identifier == "flowosPushTodoHidden" && i.Arguments.Count == 1 && i.Arguments[0] is true);
    }

    [Fact]
    public void ATouchThatBarelyMoves_DoesNotHideIt()
    {
        var cut = RenderWithPush("default");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=push-todo-row]")));
        var row = cut.Find("[data-testid=push-todo-row]");

        row.TouchStart(new Microsoft.AspNetCore.Components.Web.TouchEventArgs { ChangedTouches = [new Microsoft.AspNetCore.Components.Web.TouchPoint { ClientX = 300 }] });
        row.TouchEnd(new Microsoft.AspNetCore.Components.Web.TouchEventArgs { ChangedTouches = [new Microsoft.AspNetCore.Components.Web.TouchPoint { ClientX = 280 }] });

        Assert.Single(cut.FindAll("[data-testid=push-todo-row]"));
    }
}
