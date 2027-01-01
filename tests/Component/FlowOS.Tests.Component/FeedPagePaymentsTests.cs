using FlowOS.BuildingBlocks.Domain.Online;
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.CRM;
using FlowOS.Web.Feed;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Leasing;
using FlowOS.Web.Payments;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Radzen;
using Xunit;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Component;

// #2326 — «Оплати»: pending-payment feed items render via the canon FlowCard (reusing PaymentFeedItem,
// already proven read-only in Admin/Payments/PaymentListPage) with the Accept sheet as their next-move;
// «Записати» (Record) is a group-level trigger, always visible even with zero pending payments.
public sealed class FeedPagePaymentsTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();
    private readonly BunitJSModuleInterop _feedFocus;

    private static readonly ClientDto PayerClient = new(
        Guid.NewGuid(), "Марта", "Дорошенко", "marta@example.com", null, "Active",
        GdprConsentGiven: true, IsErased: false);

    public FeedPagePaymentsTests()
    {
        _feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        _feedFocus.SetupVoid("centreNow", _ => true).SetVoidResult();
        // #6224 — a parent re-render (the payer-mode toggle) lets FlowRing's attach/detach calls surface,
        // which a single render finishes before (mirrors FeedPageItemDeepLinkTests' identical need).
        JSInterop.SetupModule($"./js/flow-ring.js?v={AssetVersion.Current}").Mode = JSRuntimeMode.Loose;

        // #4797 — RecordPaymentSheet's own FlowClientPicker (rendered whenever it opens with no
        // PresetClient, i.e. every payments-cell trigger) resolves ICrmAdminClient at render time via
        // FlowEntityPicker → FlowDataGrid, which renders through Radzen (mirrors SendNotificationSheetTests).
        Services.AddRadzenComponents();

        var crm = Substitute.For<ICrmAdminClient>();
        crm.SearchClientsAsync(Arg.Any<TenantId>(), Arg.Any<string?>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new PagedResult<ClientDto>([PayerClient], 1, 1, 10)));
        Services.AddSingleton(crm);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(
        IActiveFeedStore store, FakePaymentClient paymentClient,
        IPaymentProviderConnectionsClient? connections = null, string? navigateTo = null, IRentChargeClient? rentClient = null)
    {
        Services.AddScoped<IActiveFeedStore>(_ => store);
        if (rentClient is not null)
            Services.AddScoped<IRentChargeClient>(_ => rentClient);
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.AddScoped<IHostPaymentClient>(_ => paymentClient);
        // #5175 — defaults to the base FlowOSTestContext fake, which returns no connections at all (no
        // online rail); tests that need one registered pass their own via `connections`.
        if (connections is not null)
            Services.AddScoped<IPaymentProviderConnectionsClient>(_ => connections);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, TenantGuid.ToString()),
        ], "test"));

        if (navigateTo is not null)
            Services.GetRequiredService<NavigationManager>().NavigateTo(navigateTo);

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());
    }

    // #3478 — the cell carries TWO kinds now, and the render loop is where a debt row can vanish without
    // a trace: it used to be `_items.OfType<PaymentFeedItem>()`, which would have dropped every debt the
    // feed source merged in and left the whole change invisible while every other test stayed green.
    // This asserts the row REACHES THE LIST, not merely that the source returned it.
    [Fact]
    public void PaymentsGroup_RendersDebtRows_AlongsidePayments()
    {
        var store = new PaymentsOnlyFeedStore([Item("Vinyasa drop-in", 15000), Debt("Хатха-йога", 25000)]);

        var cut = RenderFeed(store, new FakePaymentClient());

        Assert.Contains("Хатха-йога", cut.Markup);
        Assert.Contains("Vinyasa drop-in", cut.Markup);
        Assert.Equal(2, cut.FindAll(".fd-item").Count);
    }

    // The row must read as MONEY OWED, never as a payment: the amount shown is the outstanding balance
    // and the state word says «Не оплачено». A debt that looks like a receipt is the defect itself.
    [Fact]
    public void ADebtRow_NamesWhatIsOwed_NotAReceipt()
    {
        using var culture = UiCultureScope.Use("uk");
        var store = new PaymentsOnlyFeedStore([Debt("Хатха-йога", 25000)]);

        var cut = RenderFeed(store, new FakePaymentClient());

        Assert.Contains("Не оплачено", cut.Markup);
    }

    // #4446 — the branch used to render straight off `_items`, bypassing the `Visible` search filter
    // every other Visible-based branch (Slots, Bookings, ...) already applies.
    [Fact]
    public void PaymentsGroup_Search_FiltersRowsByDescription()
    {
        var store = new PaymentsOnlyFeedStore([Item("Vinyasa drop-in", 15000), Item("Hatha 10-pack", 90000)]);
        var cut = RenderFeed(store, new FakePaymentClient());

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".fd-item").Count));

        SearchFeedFor("Vinyasa");

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Vinyasa drop-in", cut.Markup);
            Assert.DoesNotContain("Hatha 10-pack", cut.Markup);
        });

        SearchFeedFor("zzzznonexistentxyz");

        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("Vinyasa drop-in", cut.Markup);
            Assert.DoesNotContain("Hatha 10-pack", cut.Markup);
        });
    }

    private static DebtFeedItem Debt(string description, long outstandingKopecks, DateTimeOffset? createdAt = null) =>
        new(new HostDebtView(
            Guid.NewGuid(), $"booking-{Guid.NewGuid()}", Guid.NewGuid(), description,
            outstandingKopecks, 0, outstandingKopecks, createdAt ?? DateTimeOffset.UtcNow, "Марта Дорошенко",
            HasSettlementInFlight: false));

    private static CreditFeedItem Credit(string description, long overpaidKopecks) =>
        new(new HostCreditView(
            Guid.NewGuid(), $"order-{Guid.NewGuid()}", Guid.NewGuid(), description,
            AmountDueKopecks: overpaidKopecks, SettledKopecks: overpaidKopecks * 2,
            OutstandingKopecks: -overpaidKopecks, DateTimeOffset.UtcNow, "Ірина Левченко"));

    // #4904 — the cell's fourth kind. Same defect shape as the debt test above: a row-render loop keyed
    // to a fixed set of `is` checks silently drops whatever kind is missing from it.
    private static PaymentFeedItem PaidBy(Guid payer, string name, string description)
    {
        var item = Item(description, 15000);
        return item with { Payment = item.Payment with { ClientId = payer, ClientDisplayName = name } };
    }

    // #13873 — «Оплати ›» of a student's card: the cell holds that person's rows alone, whichever of the two ids an order was keyed by, over a year, and says whose they are.
    [Fact]
    public void ALinkWithThePayer_ShowsOnlyThatPersonsRows_OverAYear_AndNamesThem()
    {
        var (client, actor, other) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var store = new PaymentsOnlyFeedStore([PaidBy(client, "Олена Коваль", "Vinyasa"), PaidBy(actor, "Олена Коваль", "Hatha"), PaidBy(other, "Олена Коваль", "Pilates")]);

        var cut = RenderFeed(store, new FakePaymentClient(), navigateTo: $"/me/feed?group=payments&payer={client}&payer={actor}");

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".fd-item").Count));
        Assert.DoesNotContain("Pilates", cut.Markup);
        Assert.Contains("«Олена Коваль»", cut.Find(".fd-filter-line").TextContent);
        Assert.Empty(cut.FindComponents<PaymentsWeekSummary>());
        Assert.Equal(FeedWindowPolicy.PayerPaymentsWindowDays, store.AskedSpan.TotalDays);
    }

    [Fact]
    public void ResettingThePerson_BringsEveryRowBack_OverTheCellsOwnWindow_AndLeavesTheAddress()
    {
        var (client, other) = (Guid.NewGuid(), Guid.NewGuid());
        var store = new PaymentsOnlyFeedStore([PaidBy(client, "Олена Коваль", "Vinyasa"), PaidBy(other, "Ірина Мороз", "Pilates")]);
        var cut = RenderFeed(store, new FakePaymentClient(), navigateTo: $"/me/feed?group=payments&payer={client}");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd-item")));

        cut.Find(".fd-filter-line button").Click();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".fd-item").Count));
        Assert.DoesNotContain("payer", Services.GetRequiredService<NavigationManager>().Uri);
        Assert.Equal(FeedWindowPolicy.PaymentsWindowDays, store.AskedSpan.TotalDays);
    }

    [Fact]
    public void APayerWithNoRows_SaysNothingWasFound_WithTheWayBack()
    {
        var store = new PaymentsOnlyFeedStore([PaidBy(Guid.NewGuid(), "Ірина Мороз", "Pilates")]);

        var cut = RenderFeed(store, new FakePaymentClient(), navigateTo: $"/me/feed?group=payments&payer={Guid.NewGuid()}");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fd-empty .fd-empty-action")));
        Assert.Empty(cut.FindAll(".fd-item"));
    }

    // The row is drawn with the payer's name, so a search for the name finds it (it read the class title and the amount only).
    [Fact]
    public void PaymentsGroup_Search_FindsThePayerByName()
    {
        var store = new PaymentsOnlyFeedStore([PaidBy(Guid.NewGuid(), "Олена Коваль", "Vinyasa"), PaidBy(Guid.NewGuid(), "Ірина Мороз", "Pilates")]);
        var cut = RenderFeed(store, new FakePaymentClient());
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".fd-item").Count));

        SearchFeedFor("Мороз");

        cut.WaitForAssertion(() => Assert.Contains("Pilates", Assert.Single(cut.FindAll(".fd-item")).TextContent));
    }

    [Fact]
    public void PaymentsGroup_RendersCreditRows_AlongsidePayments()
    {
        var store = new PaymentsOnlyFeedStore([Item("Vinyasa drop-in", 15000), Credit("Абонемент 8 занять", 30000)]);

        var cut = RenderFeed(store, new FakePaymentClient());

        Assert.Contains("Абонемент 8 занять", cut.Markup);
        Assert.Contains("Vinyasa drop-in", cut.Markup);
        Assert.Equal(2, cut.FindAll(".fd-item").Count);
    }

    // #5626 — a completed payment's CompletedAt is, by definition, always in the past, so the card used
    // to get the class-attendance past-mark («Відбулося») stacked under its own already-localized status
    // word (StudioName). It never should have: a payment is not "attended".
    [Fact]
    public void ACompletedPayment_ShowsNoPastMark_EvenThoughItsCompletedAtIsInThePast()
    {
        var store = new PaymentsOnlyFeedStore([Item("Vinyasa drop-in", 15000, "Completed", DateTimeOffset.UtcNow.AddDays(-2))]);

        var cut = RenderFeed(store, new FakePaymentClient());

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".fd-item"));
            Assert.Empty(cut.FindAll(".fc-past-label"));
        });
    }

    // #5626 — the two synthetic descriptions OrderOnBookingConfirmedHandler writes when there is no slot
    // price to name ("Booking" for a comp order, "Trial class (discounted)" for a discounted trial claim)
    // must not leak to the UI unlocalized — the same rule already applied to PaymentDto.Status.
    [Fact]
    [UkCulture]
    public void ATrialClassPayment_ShowsTheLocalizedDescription_NotTheRawEnglishLiteral()
    {
        var store = new PaymentsOnlyFeedStore([Item("Trial class (discounted)", 0, "Completed", DateTimeOffset.UtcNow.AddDays(-1))]);

        var cut = RenderFeed(store, new FakePaymentClient());

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Пробне заняття (зі знижкою)", cut.Markup);
            Assert.DoesNotContain("Trial class (discounted)", cut.Markup);
        });
    }

    // The row must read as an OVERPAYMENT, never as a receipt or a debt — «Переплата», not «Оплачено» or
    // «Не оплачено».
    [Fact]
    public void ACreditRow_NamesTheOverpayment()
    {
        using var culture = UiCultureScope.Use("uk");
        var store = new PaymentsOnlyFeedStore([Credit("Абонемент 8 занять", 30000)]);

        var cut = RenderFeed(store, new FakePaymentClient());

        Assert.Contains("Переплата", cut.Markup);
    }

    // Tapping a credit row opens CreditDetail, and the dock offers «Закрити» plus the one next-move the
    // domain has a command for (#5883, «Записати повернення»). «Зарахувати»/«Лишити» still have none.
    [Fact]
    public void TappingACreditRow_OpensCreditDetail_WithTheCloseAndRecordRefundKeys()
    {
        var store = new PaymentsOnlyFeedStore([Credit("Абонемент 8 занять", 30000)]);
        var cut = RenderFeed(store, new FakePaymentClient());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd .fd-item")));
        cut.Find(".fc-card--clickable").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<CreditDetail>()));

        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.Equal(2, dock.Current!.Keys!.Count);
    }

    // #6257 — opening a row reads the notifications about it, so its cell's badge and the bell drop together.
    // The row's id is what dispatch wrote as the CorrelationKey: the PaymentId for a payment.
    [Fact]
    public void OpeningAPaymentRow_MarksTheNotificationsAboutThatPaymentRead()
    {
        var payment = Item("Абонемент 8 занять", 30000);
        var readState = new RecordingFeedReadState();
        Services.AddScoped<IFeedReadState>(_ => readState);
        var cut = RenderFeed(new PaymentsOnlyFeedStore([payment]), new FakePaymentClient());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd .fd-item")));
        cut.Find(".lr-open").Click();

        cut.WaitForAssertion(() => Assert.Equal([payment.Payment.Id], readState.RowsMarked));
    }

    // …and the ORDER id for a credit row, because the over-settled alert is keyed by the order it is about.
    [Fact]
    public void OpeningACreditRow_MarksTheNotificationsAboutThatOrderRead()
    {
        var credit = Credit("Абонемент 8 занять", 30000);
        var readState = new RecordingFeedReadState();
        Services.AddScoped<IFeedReadState>(_ => readState);
        var cut = RenderFeed(new PaymentsOnlyFeedStore([credit]), new FakePaymentClient());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd .fd-item")));
        cut.Find(".fc-card--clickable").Click();

        cut.WaitForAssertion(() => Assert.Equal([credit.Credit.OrderId], readState.RowsMarked));
    }

    // #5883 — once the excess is recorded as returned the order no longer reads over-settled, so the row
    // leaves the cell instead of staying behind as a credit that no longer exists.
    [Fact]
    public async Task RecordingTheRefund_RemovesTheCreditRow_AndClosesTheSheet()
    {
        var store = new PaymentsOnlyFeedStore([Credit("Абонемент 8 занять", 30000)]);
        var cut = RenderFeed(store, new FakePaymentClient());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd .fd-item")));
        cut.Find(".fc-card--clickable").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<CreditDetail>()));

        var dock = Services.GetRequiredService<ShellDockState>();
        var refundKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        await cut.InvokeAsync(() => refundKey.OnClick.InvokeAsync());

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindComponents<CreditDetail>());
            Assert.Empty(cut.FindAll(".fd .fd-item"));
        });
    }

    private static readonly DateTimeOffset ListRowDay = new(2026, 10, 27, 9, 0, 0, TimeSpan.Zero);

    // #8757 — the ListRow board: the rows that ASK for a move stand first under «Потребує дії · N» with their pill, and the rest follow in the cell's own order.
    [Fact]
    public void PaymentsGroup_PutsTheRowsThatAskForAMoveFirst_UnderTheNeedsActionGroup()
    {
        using var culture = UiCultureScope.Use("uk");
        var store = new PaymentsOnlyFeedStore([Item("Vinyasa drop-in", 15000, "Completed", ListRowDay), Debt("Хатха-йога", 25000)]);

        var cut = RenderFeed(store, new FakePaymentClient());

        var group = cut.Find("[data-testid=needs-action-group]");
        Assert.Contains("Потребує дії", group.TextContent);
        Assert.Equal("1", group.QuerySelector(".fd-group-count")!.TextContent.Trim());
        Assert.Equal("Нагадати", cut.Find(".lr-pill").TextContent.Trim());
        var order = cut.FindAll(".fd > *").Select(e => e.ClassList.Contains("fd-group") ? "group" : e.ClassList.Contains("fd-item") ? "item" : "day").ToList();
        Assert.Equal("group", order[0]);
        Assert.Equal("item", order[1]);
    }

    private static readonly DateTimeOffset FoldDay = new(2026, 11, 4, 12, 0, 0, TimeSpan.Zero);

    // #9386 — a debt older than a month is not hidden but folded into «Старіші за місяць · N»; the group's count is of the rest, and the folded rows appear when it is opened, each with its age.
    [Fact]
    public void PaymentsGroup_FoldsDebtsOlderThanAMonth_AndOpensThemWithTheirAge()
    {
        using var culture = UiCultureScope.Use("uk");
        Services.AddSingleton<TimeProvider>(new FixedClock(FoldDay));
        var store = new PaymentsOnlyFeedStore([Debt("Свіжий борг", 25000, FoldDay.AddDays(-1)), Debt("Старий один", 35000, FoldDay.AddDays(-75)), Debt("Старий два", 20000, FoldDay.AddDays(-40))]);

        var cut = RenderFeed(store, new FakePaymentClient());

        Assert.Equal("1", cut.Find("[data-testid=needs-action-group] .fd-group-count").TextContent.Trim());
        var fold = cut.Find("[data-testid=older-debts] .odf-row");
        Assert.Contains("Старіші за місяць", fold.TextContent);
        Assert.Equal("2", fold.QuerySelector(".odf-count")!.TextContent.Trim());
        Assert.Equal("false", fold.GetAttribute("aria-expanded"));
        Assert.Empty(cut.FindAll("[data-testid=older-debts] .lr"));

        // The element is found again right before the click: a render between the first find and the click (the feed's own load settling) leaves the first reference pointing at a handler that no longer exists.
        cut.Find("[data-testid=older-debts] .odf-row").Click();

        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find("[data-testid=older-debts] .odf-row").GetAttribute("aria-expanded")));
        Assert.Equal(["2 міс.", "5 тиж."], cut.FindAll("[data-testid=older-debts] .lr-age").Select(e => e.TextContent.Trim()).ToList());
        Assert.Equal(2, cut.FindAll("[data-testid=older-debts] .lr-pill").Count);
    }

    [Fact]
    public void PaymentsGroup_WithOnlyOlderDebts_HasTheGroupWithoutACount_AndTheFold()
    {
        using var culture = UiCultureScope.Use("uk");
        Services.AddSingleton<TimeProvider>(new FixedClock(FoldDay));
        var store = new PaymentsOnlyFeedStore([Debt("Старий", 35000, FoldDay.AddDays(-45))]);

        var cut = RenderFeed(store, new FakePaymentClient());

        Assert.Empty(cut.FindAll("[data-testid=needs-action-group] .fd-group-count"));
        Assert.Equal("1", cut.Find("[data-testid=older-debts] .odf-count").TextContent.Trim());
    }

    [Fact]
    public void PaymentsGroup_WithNoOlderDebt_HasNoFold()
    {
        Services.AddSingleton<TimeProvider>(new FixedClock(FoldDay));
        var store = new PaymentsOnlyFeedStore([Debt("Свіжий борг", 25000, FoldDay.AddDays(-29))]);

        var cut = RenderFeed(store, new FakePaymentClient());

        Assert.Empty(cut.FindAll("[data-testid=older-debts]"));
    }

    [Fact]
    public void PaymentsGroup_WithNothingToAskFor_HasNoNeedsActionGroup()
    {
        var store = new PaymentsOnlyFeedStore([Item("Vinyasa drop-in", 15000, "Completed", ListRowDay)]);

        var cut = RenderFeed(store, new FakePaymentClient());

        Assert.Empty(cut.FindAll("[data-testid=needs-action-group]"));
        Assert.Empty(cut.FindAll(".lr-pill"));
    }

    // #9028 — the day dividers are asked for the history rows only, so a row that asks for a move above them must not shift the index the divider reads.
    [Fact]
    public void PaymentsGroup_WithARowThatAsks_DrawsTheDividersOfTheDaysBelowItAtTheirOwnDates()
    {
        using var culture = UiCultureScope.Use("uk");
        // A row of another year writes its year and a row of today its weekday: the studio stands a few days after the rows.
        Services.AddSingleton(new FlowOS.Web.Scheduling.StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), new FixedClock(ListRowDay.AddDays(3))));
        var store = new PaymentsOnlyFeedStore([
            Debt("Хатха-йога", 25000),
            Item("Vinyasa drop-in", 15000, "Completed", ListRowDay),
            Item("Pilates", 12000, "Completed", ListRowDay.AddDays(-2))]);

        var cut = RenderFeed(store, new FakePaymentClient());

        Assert.NotEmpty(cut.FindAll("[data-testid=needs-action-group]"));
        var dates = cut.FindAll(".fd-day .fd-day-date").Select(e => e.TextContent.Trim()).ToList();
        Assert.Equal(["27 жовтня", "25 жовтня"], dates);
    }

    [Fact]
    public void TappingRemind_AsksThePayerOnce_AndSaysSo()
    {
        using var culture = UiCultureScope.Use("uk");
        var debt = Debt("Хатха-йога", 25000);
        var paymentClient = new FakePaymentClient();
        var cut = RenderFeed(new PaymentsOnlyFeedStore([debt]), paymentClient);

        cut.Find(".lr-pill").Click();

        cut.WaitForAssertion(() => Assert.Equal("Нагадування надіслано", cut.Find("[data-testid=row-action-notice]").TextContent.Trim()));
        Assert.Equal([debt.Debt.SubjectRef], paymentClient.Reminded);
    }

    [Fact]
    public void TappingRemind_WhenTheDomainRefuses_ShowsItsReason_NotASuccess()
    {
        using var culture = UiCultureScope.Use("uk");
        var paymentClient = new FakePaymentClient { RemindException = new InvalidOperationException("payment.reminder_too_soon") };
        var cut = RenderFeed(new PaymentsOnlyFeedStore([Debt("Хатха-йога", 25000)]), paymentClient);

        cut.Find(".lr-pill").Click();

        cut.WaitForAssertion(() => Assert.Contains("вже надсилали", cut.Find("[data-testid=row-action-notice]").TextContent));
        Assert.Empty(paymentClient.Reminded);
    }

    // #9386 — a debt that cannot be reminded about (its booking lapsed, its attempt expired) stays on the list as a debt, but it does not ask for a move: no pill, and not under «Потребує дії».
    [Fact]
    public void ADebtThatCannotBeRemindedAbout_HasNoPill_AndIsNotUnderNeedsAction()
    {
        using var culture = UiCultureScope.Use("uk");
        var stale = Debt("Хатха-йога", 25000);
        var store = new PaymentsOnlyFeedStore([stale with { Debt = stale.Debt with { Remindable = false } }, Debt("Пілатес", 15000)]);

        var cut = RenderFeed(store, new FakePaymentClient());

        Assert.Equal("1", cut.Find("[data-testid=needs-action-group] .fd-group-count").TextContent.Trim());
        Assert.Single(cut.FindAll(".lr-pill"));
        Assert.Equal(2, cut.FindAll(".fd-item").Count);
    }

    // The list was read before the order changed: the refusal is shown, and a settled or voided order leaves the list instead of staying as a row that can only fail again.
    [Theory]
    [InlineData("payment.order_voided", 1)]
    [InlineData("payment.order_already_settled", 1)]
    [InlineData("payment.order_lapsed", 2)]
    [InlineData("payment.order_attempt_expired", 2)]
    public void TappingRemind_OnAnOrderThatChangedMeanwhile_SettlesTheRow(string refusal, int rowsLeft)
    {
        using var culture = UiCultureScope.Use("uk");
        var stale = Debt("Хатха-йога", 25000);
        var other = Debt("Пілатес", 15000);
        other = other with { Debt = other.Debt with { ClientDisplayName = "Олена Коваль" } };
        var paymentClient = new FakePaymentClient { RemindException = new InvalidOperationException(refusal) };
        var cut = RenderFeed(new PaymentsOnlyFeedStore([stale, other]), paymentClient);

        cut.FindAll(".lr-pill").Single(p => p.GetAttribute("aria-label")!.Contains("Марта")).Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.Find("[data-testid=row-action-notice]").TextContent));
        Assert.Equal(rowsLeft, cut.FindAll(".fd-item").Count);
        var pills = cut.FindAll(".lr-pill");
        Assert.Single(pills);
        Assert.Contains("Олена", pills[0].GetAttribute("aria-label"));
    }

    [Fact]
    public void TappingRefund_OpensThePaymentSheet_ItDoesNotRefundFromThePill()
    {
        var owed = Item("Абонемент 8 занять", 30000, "RefundOwed", ListRowDay);
        var cut = RenderFeed(new PaymentsOnlyFeedStore([owed]), new FakePaymentClient());

        cut.Find(".lr-pill").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<PaymentDetail>()));
    }

    // #9022 — the swipe key «Повернути» is on a payment that owes a refund, and its sheet (not the payment's own) opens from it.
    [Fact]
    public void RefundOwedRow_CarriesTheSwipeKey_AndItOpensTheRefundSheet()
    {
        using var culture = UiCultureScope.Use("uk");
        var owed = Item("Абонемент 8 занять", 30000, "RefundOwed", ListRowDay);
        var cut = RenderFeed(new PaymentsOnlyFeedStore([owed]), new FakePaymentClient());

        var key = Assert.Single(cut.FindAll(".fsr-key"));
        Assert.Equal("Повернути", key.TextContent.Trim());
        Assert.Contains("fsr-key--ouchre", key.ClassName);

        key.Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<RefundSheet>()));
        Assert.Empty(cut.FindComponents<PaymentDetail>());
    }

    // #12414 — on a refund the provider could not confirm, the same swipe key asks what happened instead of sending the refund again.
    [Fact]
    public void SwipeRefundOnAnUnconfirmedRefund_OpensTheUnconfirmedSheet()
    {
        var owed = Item("Абонемент 8 занять", 30000, "RefundOwed", ListRowDay);
        var client = new FakePaymentClient { UnconfirmedAttempt = owed.Payment with { Id = Guid.NewGuid(), Status = "Pending", Kind = "Refund" } };
        var cut = RenderFeed(new PaymentsOnlyFeedStore([owed]), client);

        Assert.Single(cut.FindAll(".fsr-key")).Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<UnconfirmedRefundSheet>()));
        Assert.Empty(cut.FindComponents<RefundSheet>());
    }

    // #12429 — after a refund the row is what is stored, not «returned in full»: a part leaves the rest owed, with its figure and its swipe key.
    [Theory]
    [InlineData("RefundOwed", 30000, 1, "50")]
    [InlineData("Refunded", 0, 0, "350")]
    public async Task AfterARefund_TheRowIsReadAgain(string storedStatus, long returned, int keys, string figure)
    {
        using var culture = UiCultureScope.Use("uk");
        var owed = Item("Абонемент 8 занять", 35000, "RefundOwed", ListRowDay);
        var client = new FakePaymentClient { NextStatus = owed.Payment with { Status = storedStatus, ReturnedKopecks = returned } };
        var cut = RenderFeed(new PaymentsOnlyFeedStore([owed]), client);
        Assert.Single(cut.FindAll(".fsr-key")).Click();
        var sheet = cut.WaitForComponent<RefundSheet>();

        await cut.InvokeAsync(() => sheet.Instance.OnSettled.InvokeAsync());

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(keys, cut.FindAll(".fsr-key").Count);
            // The whole figure, not a part of it: «350 ₴» contains «50 ₴».
            var amounts = cut.FindAll(".lr-amount, .lr-amount-inline").Select(e => new string(e.TextContent.Where(char.IsDigit).ToArray())).Distinct().ToList();
            Assert.Equal([figure], amounts);
        });
    }

    // #12451 — what the refund made owed again is in the list at once, not after the view is reopened.
    [Fact]
    public async Task AfterARefund_TheRowItMadeIsListedAtOnce()
    {
        using var culture = UiCultureScope.Use("uk");
        var owed = Item("Абонемент 8 занять", 35000, "RefundOwed", ListRowDay);
        var stored = new List<IEventFeedItem> { owed };
        var client = new FakePaymentClient { NextStatus = owed.Payment with { ReturnedKopecks = 30000 } };
        var cut = RenderFeed(new PaymentsOnlyFeedStore(stored), client);
        Assert.Single(cut.FindAll(".fsr-key")).Click();
        var sheet = cut.WaitForComponent<RefundSheet>();
        stored.Add(Debt("Хатха-йога", 30000));

        await cut.InvokeAsync(() => sheet.Instance.OnSettled.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains("Хатха-йога", cut.Markup));
        Assert.Single(cut.FindAll(".fsr-key"));
    }

    // #12451 — a failed source reads empty: a list read again without the refunded payment must not wipe the rows on screen.
    [Fact]
    public async Task WhenTheListReadsEmptyAfterARefund_TheRowsStay()
    {
        var owed = Item("Абонемент 8 занять", 35000, "RefundOwed", ListRowDay);
        var stored = new List<IEventFeedItem> { owed };
        var client = new FakePaymentClient { NextStatus = owed.Payment with { ReturnedKopecks = 30000 } };
        var cut = RenderFeed(new PaymentsOnlyFeedStore(stored), client);
        Assert.Single(cut.FindAll(".fsr-key")).Click();
        var sheet = cut.WaitForComponent<RefundSheet>();
        stored.Clear();

        await cut.InvokeAsync(() => sheet.Instance.OnSettled.InvokeAsync());
        await cut.InvokeAsync(() => { });

        Assert.Single(cut.FindAll(".fsr-key"));
    }

    [Fact]
    public async Task WhenTheRowCannotBeReadAgain_ItStaysOwed()
    {
        var owed = Item("Абонемент 8 занять", 35000, "RefundOwed", ListRowDay);
        var cut = RenderFeed(new PaymentsOnlyFeedStore([owed]), new FakePaymentClient { StatusException = new InvalidOperationException("boom") });
        Assert.Single(cut.FindAll(".fsr-key")).Click();
        var sheet = cut.WaitForComponent<RefundSheet>();

        await cut.InvokeAsync(() => sheet.Instance.OnSettled.InvokeAsync());

        Assert.Empty(cut.FindComponents<RefundSheet>());
        Assert.Single(cut.FindAll(".fsr-key"));
    }

    [Fact]
    public void PendingPaymentRow_HasNoSwipeKey_ARefundIsNotOwedOnIt()
    {
        var cut = RenderFeed(new PaymentsOnlyFeedStore([Item("Vinyasa drop-in", 15000)]), new FakePaymentClient());

        Assert.Empty(cut.FindAll(".fsr-key"));
    }

    [Fact]
    public void PaymentsGroup_RendersPendingPayments_ViaFlowCard()
    {
        var store = new PaymentsOnlyFeedStore([Item("Vinyasa drop-in", 15000)]);
        var paymentClient = new FakePaymentClient();

        var cut = RenderFeed(store, paymentClient);

        cut.WaitForAssertion(() => Assert.Contains("Vinyasa drop-in", cut.Markup));
        Assert.NotEmpty(cut.FindAll(".lr"));
    }

    // #2440 — StudioName carries the payment status (an intentional slot reuse); the raw enum string
    // ("Pending") must not leak to the UI unlocalized.
    [Fact]
    public void PaymentsGroup_RendersLocalizedStatus_NotRawEnumString()
    {
        using var culture = UiCultureScope.Use("uk");
        var store = new PaymentsOnlyFeedStore([Item("Vinyasa drop-in", 15000)]);
        var paymentClient = new FakePaymentClient();

        var cut = RenderFeed(store, paymentClient);

        cut.WaitForAssertion(() => Assert.EndsWith("Очікує", cut.Find(".lr-detail").TextContent.Trim()));
        Assert.DoesNotContain("Pending", cut.Markup);
    }

    // #2479 — the cell carries TWO group-level triggers, and both must survive an empty window: «Записати»
    // (record a payment already taken) and «Новий чек» (the retired /admin/payments screen's checkout link,
    // routing to the checkout FORM). Neither is an item next-move — no payment exists to open until one is
    // submitted — which is why they sit above the drum rather than on a row.
    // #2479 — the redirect's promise, as a test. /admin/payments redirects to /me/feed?group=payments,
    // and a full page load starts a FRESH circuit: ActiveFacetState resets to the default (student), whose
    // ring has no «Оплати» cell at all. Without switching to the facet that owns the requested cell, the
    // operator following an old bookmark lands on their own student feed and the ?group= is silently
    // ignored — the fold would be lying about the route surviving. Caught by live verification, not by
    // any unit test: the redirect itself worked, the destination was simply the wrong ring.
    [Fact]
    public void RequestedGroup_OfTheHostRing_OpensForTheOwnerOfASpace_WithoutAnyFacet()
    {
        // A role-aware store, because the real FeedGroupPolicy is: «Оплати» exists in the HOST ring only.
        // A fake that hands the cell to every facet cannot reproduce the bug — it simulates a world in
        // which the defect is impossible.
        var store = new HostOnlyPaymentsFeedStore([Item("Vinyasa drop-in", 15000)]);
        Services.AddScoped<IActiveFeedStore>(_ => store);
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.AddScoped<IHostPaymentClient>(_ => new FakePaymentClient());

        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/feed?group=payments");

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, TenantGuid.ToString()),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
        ], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        // D52-N1 / #9332: the owner of a space has the Host ring by default, so a folded /admin/payments lands on its cell with nothing to switch.
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fd .fd-item")));
    }

    // D52-K5 (layer 5c, boards DockActions / Payments): below 768 px the cell's two top rows stand in the dock's «Дії» column. The cell registers them (and its filter) and marks the rows so the stylesheet can hide them
    // there; leaving the cell withdraws the registration.
    [Fact]
    public void PaymentsCell_RegistersItsActionsAndFilterWithTheDock_AndMarksTheTopRows()
    {
        var store = new HostOnlyPaymentsFeedStore([Item("Vinyasa drop-in", 15000)]);
        Services.AddScoped<IActiveFeedStore>(_ => store);
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.AddScoped<IHostPaymentClient>(_ => new FakePaymentClient());
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/feed?group=payments");
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, TenantGuid.ToString()),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
        ], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());

        var state = Services.GetRequiredService<ShellActionsState>();
        cut.WaitForAssertion(() => Assert.NotNull(state.Current));
        Assert.True(state.Current!.Actions[0].Create);
        Assert.NotNull(state.Current.Filter);
        Assert.NotEmpty(cut.FindAll(".fha-cell"));
    }

    // Mirrors FeedGroupPolicy: the payments cell belongs to the HOST ring, and the student ring has a
    // single «Актуальне» that carries nothing here.
    private sealed class HostOnlyPaymentsFeedStore(IReadOnlyList<PaymentFeedItem> items) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
        {
            var groups = new List<FeedGroup>
            {
                new(FeedGroupPolicy.ActualId, "Feed.GroupActual", AllowsCreate: false, FeedRole.Student,
                    (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([])),
            };

            if (roles.Contains(FlowOSRoles.Host))
            {
                groups.Add(new FeedGroup(FeedGroupPolicy.PaymentsId, "Feed.GroupPayments", AllowsCreate: false, FeedRole.Payments,
                    (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([.. items])));
            }

            return Task.FromResult<IReadOnlyList<FeedGroup>>(groups);
        }
    }

    // #2479 — the fold's whole point, as a test. «Оплати» is a WINDOW on the «зараз» axis, not a
    // pending-only to-do list: a PENDING payment is what still lies ahead of the operator (it awaits
    // their move), so it sits ABOVE; a settled one is history, BELOW. The boundary row — the drum's
    // «зараз» — is the first settled payment. Status is not decoration here: it is what places a row.
    [Fact]
    public void PaymentsCell_PutsPendingAboveZaraz_AndSettledHistoryBelow()
    {
        var oldPending = Item("Vinyasa drop-in", 15000, "Pending", DateTimeOffset.UtcNow.AddDays(-30));
        var newAccepted = Item("Membership", 90000, "Accepted", DateTimeOffset.UtcNow.AddDays(-1));
        var oldRefunded = Item("Masterclass", 40000, "Refunded", DateTimeOffset.UtcNow.AddDays(-10));
        var store = new PaymentsOnlyFeedStore([newAccepted, oldRefunded, oldPending]);

        var cut = RenderFeed(store, new FakePaymentClient());

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".fd .fd-item").Count));
        var rows = cut.FindAll(".fd .fd-item");

        // The 30-day-old PENDING payment leads, ahead of a settled one accepted yesterday: an unaccepted
        // payment is not "the past" just because it is old — it is the thing you have yet to do.
        Assert.Contains("Vinyasa drop-in", rows[0].TextContent);
        Assert.Contains("Membership", rows[1].TextContent);   // settled history, newest first
        Assert.Contains("Masterclass", rows[2].TextContent);

        // «зараз» is the boundary: the first settled row carries the marker feed-focus.js centres on.
        Assert.Equal("true", rows[1].GetAttribute("data-fd-now"));
        Assert.Null(rows[0].GetAttribute("data-fd-now"));
    }

    [Fact]
    public void PaymentsGroup_BothGroupTriggers_StayVisible_WhenTheWindowIsEmpty()
    {
        var store = new PaymentsOnlyFeedStore([]);
        // #5175 — «Новий чек» now needs a Connected online rail to render at all; this test is about the
        // empty-window case, not the no-rail case, so it declares one explicitly rather than relying on
        // an implicit default (that implicit-default gap is exactly what let #5175 through unnoticed).
        var cut = RenderFeed(store, new FakePaymentClient(), new ConnectedOnlineRail());

        // Both triggers are the head keys (D52-K4/K9), not rows: «Записати» opens a sheet
        // (button, aria-haspopup=dialog) and «Новий чек» opens the sheet «Посилання на оплату» (#10670) — a button too, no longer an anchor to the old page.
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("button.fha-cell").Count));
        Assert.Empty(cut.FindAll("a.fha-cell"));
    }

    // #5175 — «Нова оплата» rendered unconditionally: a studio with no online rail at all (the default
    // fake's empty connection list, the common case for any not-yet-connected tenant) still saw a live
    // "New checkout" link into a form that could only fail after being filled in. «Записати» carries no
    // such gate — it must stay visible regardless.
    [Fact]
    public void NewCheckoutTrigger_IsHidden_WhenTheStudioHasNoOnlineRailConnected()
    {
        var store = new PaymentsOnlyFeedStore([]);
        var cut = RenderFeed(store, new FakePaymentClient());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.fha-cell")));
        Assert.Empty(cut.FindAll("a.fha-cell"));
        Assert.DoesNotContain("New checkout", cut.Markup);
    }

    // The exact reported shape (#5175, live on prod): a studio with ONLY in-person payment configured —
    // PrivatBankTerminal is Connected, but PaymentProviderRail.IsOnline() is false for it — must not see
    // «Новий чек» either. A bare "any connection exists" check would have re-introduced the bug in a new
    // shape instead of fixing it.
    [Fact]
    public void NewCheckoutTrigger_IsHidden_WhenOnlyAnInPersonTerminalIsConnected()
    {
        var store = new PaymentsOnlyFeedStore([]);
        var cut = RenderFeed(store, new FakePaymentClient(), new ConnectedOnlineRail(PaymentProvider.PrivatBankTerminal));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.fha-cell")));
        Assert.Empty(cut.FindAll("a.fha-cell"));
    }

    // #6430 — the trigger answers the same question as CheckoutPage's own gate: any Connected IsOnline()
    // rail. It was LiqPay-only until #5180 moved CheckoutPage's submit onto the provider-agnostic
    // GenerateOnlineCheckoutCommand; the page was widened then and this trigger was not, which left a
    // monobank-only studio with no way to reach the form or its checkout QR (#6360).
    [Theory]
    [InlineData(PaymentProvider.Monobank)]
    [InlineData(PaymentProvider.LiqPay)]
    public void NewCheckoutTrigger_Renders_WhenAnOnlineRailIsConnected(PaymentProvider provider)
    {
        var store = new PaymentsOnlyFeedStore([]);
        var cut = RenderFeed(store, new FakePaymentClient(), new ConnectedOnlineRail(provider));

        // #10670 — it opens the sheet «Посилання на оплату»; it is a button, no longer an anchor to the old page /admin/payments/checkout.
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("button.fha-cell").Count));
        Assert.Empty(cut.FindAll("a.fha-cell"));
    }

    [Fact]
    public void PaymentsGroup_RecordTrigger_StaysVisible_WhenNoPendingPayments()
    {
        var store = new PaymentsOnlyFeedStore([]);
        var paymentClient = new FakePaymentClient();

        var cut = RenderFeed(store, paymentClient);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.fha-cell")));
    }

    [Fact]
    public async Task TappingRow_OpensPaymentDetail_AndTheDockAcceptKey_CallsAcceptAsync_AndRemovesItem()
    {
        var item = Item("Vinyasa drop-in", 15000);
        var store = new PaymentsOnlyFeedStore([item]);
        var paymentClient = new FakePaymentClient();

        var cut = RenderFeed(store, paymentClient);

        // The standard row law (#2434): rows in the .fd drum, tap → PaymentDetail, accept on the dock.
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd .fd-item")));
        cut.Find(".lr-open").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<PaymentDetail>()));

        var dock = Services.GetRequiredService<ShellDockState>();
        // The accept key is disabled until a method is chosen — the sheet body owns that input.
        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "check" && !k.Enabled);
        cut.Find(".pd-opt").Click();

        var acceptKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        Assert.True(acceptKey.Enabled);
        await cut.InvokeAsync(() => acceptKey.OnClick.InvokeAsync());

        cut.WaitForAssertion(() =>
        {
            Assert.True(paymentClient.AcceptCalled);
            Assert.Equal(TenantGuid, paymentClient.LastAcceptTenantId);
            Assert.Equal(item.Payment.Id, paymentClient.LastAcceptPaymentId);
            Assert.Empty(cut.FindComponents<PaymentDetail>()); // sheet closed
            Assert.Empty(cut.FindAll(".fd .fd-item"));         // accepted payment left the feed
        });
    }

    // #6239 — the badge counts what is outstanding, and accepting IS the mutation that changes it
    // (#5953 shipped this fix for «Оренда»'s HostLeases; «Оплати» had never received it). The count must
    // be re-read right after Accept succeeds, not only on the cell's next full load.
    [Fact]
    public async Task AcceptingAPayment_RefreshesTheOutstandingBadge_WithoutSwitchingCells()
    {
        var item = Item("Vinyasa drop-in", 15000);
        var store = new CountedPaymentsFeedStore([item]);
        var paymentClient = new FakePaymentClient();

        var cut = RenderFeed(store, paymentClient);

        cut.WaitForAssertion(() => Assert.True(store.CountsAsked >= 1));
        var countsBefore = store.CountsAsked;

        cut.Find(".lr-open").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<PaymentDetail>()));
        cut.Find(".pd-opt").Click();

        var dock = Services.GetRequiredService<ShellDockState>();
        var acceptKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        // What accepting the payment would leave behind: nothing outstanding any more.
        store.Outstanding = 0;
        await cut.InvokeAsync(() => acceptKey.OnClick.InvokeAsync());

        // The badge is re-read right after the accept (the «Прочитати все» row that used to show it is gone, owner 03.11): the cell asked for its counts again.
        cut.WaitForAssertion(() => Assert.True(store.CountsAsked > countsBefore));
    }

    [Fact]
    public async Task ClickingRecordTrigger_OpensRecordSheet_SearchingAClient_AndConfirming_CallsRecordOfflineAsync()
    {
        var store = new PaymentsOnlyFeedStore([]);
        var paymentClient = new FakePaymentClient();

        var cut = RenderFeed(store, paymentClient);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.fha-cell")));
        cut.Find("button.fha-cell").Click();

        // #2964 — the record form is a detail-sheet-family member now: it opens in the pane, not a bespoke
        // `.pay-sheet`, and «Записати» is a dock key, not an inline `.pay-confirm` button.
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<RecordPaymentSheet>()));

        // #2941 — the record sheet's fields are FlowLineField (§4a); they fire on change, keyed by name.
        cut.Find("input[name='pay-desc']").Change("Cash for a drop-in");   // description
        cut.Find("input[name='pay-amount']").Change("300");                // amount (UAH)

        var dock = Services.GetRequiredService<ShellDockState>();
        // The record key is disabled until the form is valid — the sheet body owns those inputs.
        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "check" && !k.Enabled);
        cut.Find(".rps-opt").Click();

        // #4797 — still disabled: description + amount + method chosen, but no client. The Payments
        // cell's generic trigger opens with no PresetClient, so a real client must be searched and picked.
        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "check" && !k.Enabled);
        SelectClient(cut);

        var recordKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        Assert.True(recordKey.Enabled);
        await cut.InvokeAsync(() => recordKey.OnClick.InvokeAsync());

        cut.WaitForAssertion(() =>
        {
            Assert.True(paymentClient.RecordCalled);
            Assert.Equal(TenantGuid, paymentClient.LastRecordTenantId);
            Assert.Equal(PayerClient.Id, paymentClient.LastRecordClientId);
            Assert.Equal(30000, paymentClient.LastRecordAmountKopecks);
            Assert.Empty(cut.FindComponents<RecordPaymentSheet>()); // sheet closed
        });
    }

    // #4797 — the core of the task: a payment cannot be recorded without an identified client. Before the
    // fix, Client was an optional free-typed name with no effect on which PaymentClientId the payment
    // recorded against — this asserts the dock key itself refuses to enable without a real, resolved one.
    [Fact]
    public void RecordSheet_RequiresAClient_DockKeyStaysDisabledUntilOneIsChosen()
    {
        var store = new PaymentsOnlyFeedStore([]);
        var cut = RenderFeed(store, new FakePaymentClient());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.fha-cell")));
        cut.Find("button.fha-cell").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<RecordPaymentSheet>()));

        cut.Find("input[name='pay-desc']").Change("Cash for a drop-in");
        cut.Find("input[name='pay-amount']").Change("300");
        cut.Find(".rps-opt").Click();

        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "check" && !k.Enabled);

        SelectClient(cut);

        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "check" && k.Enabled);
    }

    // #4797 — client is required and now leads the body (there is no field before it to require-before-
    // optional against any more: Description/Amount/Method all follow it).
    [Fact]
    public void RecordSheet_RendersTheClientPickerFirst()
    {
        var store = new PaymentsOnlyFeedStore([]);
        var cut = RenderFeed(store, new FakePaymentClient());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.fha-cell")));
        cut.Find("button.fha-cell").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<RecordPaymentSheet>()));

        var markup = cut.Markup;
        var clientPicker = markup.IndexOf("flow-client-picker", StringComparison.Ordinal);
        Assert.True(clientPicker >= 0, "expected a FlowClientPicker in the record sheet's body");
        Assert.True(clientPicker < markup.IndexOf("name=\"pay-desc\"", StringComparison.Ordinal));
        Assert.True(clientPicker < markup.IndexOf("name=\"pay-amount\"", StringComparison.Ordinal));
        Assert.True(clientPicker < markup.IndexOf("rps-methods", StringComparison.Ordinal));
    }

    // #6224 — the mode toggle defaults to CRM search (index 0), byte-identical to pre-#6224 behaviour;
    // switching to the second option ("Event") swaps FlowClientPicker for FlowSlotPicker.
    [Fact]
    public async Task RecordSheet_PayerModeToggle_DefaultsToCrm_SwitchingToEvent_ShowsSlotPickerInstead()
    {
        var scheduleClient = new FakeScheduleAdminClient();
        Services.AddSingleton<IScheduleAdminClient>(scheduleClient);
        Services.AddSingleton<ISignUpListClient>(new FakeSignUpListClient(new SignUpListView([], [])));

        var store = new PaymentsOnlyFeedStore([]);
        var cut = RenderFeed(store, new FakePaymentClient());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.fha-cell")));
        cut.Find("button.fha-cell").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<RecordPaymentSheet>()));

        Assert.Single(cut.FindComponents<FlowClientPicker>());
        Assert.Empty(cut.FindComponents<FlowSlotPicker>());

        // Scoped to RecordPaymentSheet: FeedPage's own toolbar (FlowFeedToolbar) also renders a
        // FlowSegmented, which an unscoped FindComponent matches FIRST (mirrors SelectClient's own
        // .flow-client-picker scoping note above, same trap).
        var sheet = cut.FindComponent<RecordPaymentSheet>();
        await cut.InvokeAsync(() => sheet.FindComponent<FlowSegmented>().Instance.ActiveIndexChanged.InvokeAsync(1));

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindComponents<FlowClientPicker>());
            Assert.Single(cut.FindComponents<FlowSlotPicker>());
        });
    }

    // #6224 — the DoD's core assertion: the roster row's real CRM client id (never the recording host's
    // own actor id) reaches RecordOfflineAsync, exactly as the CRM-search path's client id already does
    // (#4797's regression bar, now proven for the second path too).
    [Fact]
    public async Task RecordSheet_EventAndRosterPath_SelectingSlotThenParticipant_AndConfirming_CallsRecordOfflineAsync_WithRosterClientId()
    {
        var slot = new ScheduleSlotDto(
            Guid.NewGuid(), "Ранкова Hatha",
            DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1),
            10, "BookingOpen");
        var scheduleClient = new FakeScheduleAdminClient();
        scheduleClient.Slots.Add(slot);
        Services.AddSingleton<IScheduleAdminClient>(scheduleClient);

        var rosterClientId = Guid.NewGuid();
        var participant = new SignUpEntry(rosterClientId, "Ірина Бондар", "+380501112233", null, true);
        Services.AddSingleton<ISignUpListClient>(new FakeSignUpListClient(new SignUpListView([participant], [])));

        var store = new PaymentsOnlyFeedStore([]);
        var paymentClient = new FakePaymentClient();
        var cut = RenderFeed(store, paymentClient);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.fha-cell")));
        cut.Find("button.fha-cell").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<RecordPaymentSheet>()));

        cut.Find("input[name='pay-desc']").Change("Cash after class");
        cut.Find("input[name='pay-amount']").Change("300");
        cut.Find(".rps-opt").Click();

        // Scoped to RecordPaymentSheet — see the identical note in the toggle test above.
        var sheet = cut.FindComponent<RecordPaymentSheet>();
        await cut.InvokeAsync(() => sheet.FindComponent<FlowSegmented>().Instance.ActiveIndexChanged.InvokeAsync(1));

        var dock = Services.GetRequiredService<ShellDockState>();
        // No event chosen yet — same "disabled until valid" shape the CRM-search mode already has.
        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "check" && !k.Enabled);

        await cut.InvokeAsync(() => sheet.FindComponent<FlowSlotPicker>().Instance.SelectedChanged.InvokeAsync(slot));

        // Event chosen, participant not yet — still disabled.
        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "check" && !k.Enabled);

        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<FlowEntityPicker<SignUpEntry>>()));
        await cut.InvokeAsync(() =>
            cut.FindComponent<FlowEntityPicker<SignUpEntry>>().Instance.OnSelect.InvokeAsync(participant));

        var recordKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        Assert.True(recordKey.Enabled);
        await cut.InvokeAsync(() => recordKey.OnClick.InvokeAsync());

        cut.WaitForAssertion(() =>
        {
            Assert.True(paymentClient.RecordCalled);
            Assert.Equal(rosterClientId, paymentClient.LastRecordClientId);
            Assert.Equal(30000, paymentClient.LastRecordAmountKopecks);
            Assert.Empty(cut.FindComponents<RecordPaymentSheet>()); // sheet closed
        });
    }

    // #6424 — «Tap-to-Phone» (deliberately not «Термінал», the word the `pos` option already owns here),
    // gated the same way «Payment QR» is on EventDetail: no key for what the tenant cannot do.
    [Fact]
    public void RecordSheet_WithATerminalRail_OffersTapToPhone()
    {
        var store = new PaymentsOnlyFeedStore([]);
        var cut = RenderFeed(store, new FakePaymentClient { HasTerminalRail = true });

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.fha-cell")));
        cut.Find("button.fha-cell").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<RecordPaymentSheet>()));

        cut.WaitForAssertion(() => Assert.Contains(cut.FindAll(".rps-opt-label"), o => o.TextContent == "Tap-to-Phone"));
    }

    [Fact]
    public void RecordSheet_WithoutATerminalRail_OffersNoTapToPhone()
    {
        var store = new PaymentsOnlyFeedStore([]);
        var cut = RenderFeed(store, new FakePaymentClient());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.fha-cell")));
        cut.Find("button.fha-cell").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<RecordPaymentSheet>()));

        Assert.DoesNotContain(cut.FindAll(".rps-opt-label"), o => o.TextContent == "Tap-to-Phone");
    }

    // Selecting «Tap-to-Phone» does NOT call RecordOfflineAsync — it starts an async charge and the body
    // morphs into the in-flight state (canon: TerminalChargeSheet), no accept key while it waits.
    [Fact]
    public async Task RecordSheet_SelectingTapToPhone_StartsTheChargeInsteadOfRecording()
    {
        var store = new PaymentsOnlyFeedStore([]);
        var paymentId = Guid.NewGuid();
        var paymentClient = new FakePaymentClient
        {
            HasTerminalRail = true,
            NextTerminalCharge = new HostTerminalChargeResult(paymentId, "intent://terminal.mono.bank/payment/start?id=abc"),
        };
        var cut = RenderFeed(store, paymentClient);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.fha-cell")));
        cut.Find("button.fha-cell").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<RecordPaymentSheet>()));
        cut.Find("input[name='pay-desc']").Change("Membership, sold at the desk");
        cut.Find("input[name='pay-amount']").Change("300");
        cut.FindAll(".rps-opt").Single(o => o.TextContent.Contains("Tap-to-Phone")).Click();
        SelectClient(cut);

        var dock = Services.GetRequiredService<ShellDockState>();
        var recordKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        await cut.InvokeAsync(() => recordKey.OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Equal(30000, paymentClient.LastTerminalChargeAmount));
        Assert.False(paymentClient.RecordCalled);
        // Still open — an async charge does not close the sheet the way a synchronous record does.
        Assert.Single(cut.FindComponents<RecordPaymentSheet>());
        cut.WaitForAssertion(() => Assert.Equal("intent://terminal.mono.bank/payment/start?id=abc", cut.Find(".rps-terminal-link").GetAttribute("href")));
        Assert.DoesNotContain(dock.Current!.Keys!, k => k.IconName == "check");
    }

    // #6424 — the in-flight state's own bounded poll. CheckTerminalChargeStatusAsync is the internal,
    // directly-invokable tick (InternalsVisibleTo, mirrors PaymentDetail's #6441 CheckLiveStatusAsync).
    [Fact]
    public async Task RecordSheet_TerminalPoll_DetectsSettlement_ClosesTheSheet()
    {
        var store = new PaymentsOnlyFeedStore([]);
        var paymentId = Guid.NewGuid();
        var paymentClient = new FakePaymentClient
        {
            HasTerminalRail = true,
            NextTerminalCharge = new HostTerminalChargeResult(paymentId, "intent://terminal.mono.bank/payment/start?id=abc"),
        };
        var cut = RenderFeed(store, paymentClient);
        cut.Find("button.fha-cell").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<RecordPaymentSheet>()));
        cut.Find("input[name='pay-desc']").Change("Membership, sold at the desk");
        cut.Find("input[name='pay-amount']").Change("300");
        cut.FindAll(".rps-opt").Single(o => o.TextContent.Contains("Tap-to-Phone")).Click();
        SelectClient(cut);
        var dock = Services.GetRequiredService<ShellDockState>();
        await cut.InvokeAsync(() => dock.Current!.Keys!.Single(k => k.IconName == "check").OnClick.InvokeAsync());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".rps-terminal-link")));
        paymentClient.TerminalStatusSequence.Enqueue("Completed");
        var sheet = cut.FindComponent<RecordPaymentSheet>();

        var stop = await cut.InvokeAsync(() => sheet.Instance.CheckTerminalChargeStatusAsync(paymentId, CancellationToken.None));

        Assert.True(stop);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindComponents<RecordPaymentSheet>()));
    }

    [Fact]
    public async Task RecordSheet_TerminalPoll_DetectsDecline_ReturnsToTheMethodChooser()
    {
        var store = new PaymentsOnlyFeedStore([]);
        var paymentId = Guid.NewGuid();
        var paymentClient = new FakePaymentClient
        {
            HasTerminalRail = true,
            NextTerminalCharge = new HostTerminalChargeResult(paymentId, "intent://terminal.mono.bank/payment/start?id=abc"),
        };
        var cut = RenderFeed(store, paymentClient);
        cut.Find("button.fha-cell").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<RecordPaymentSheet>()));
        cut.Find("input[name='pay-desc']").Change("Membership, sold at the desk");
        cut.Find("input[name='pay-amount']").Change("300");
        cut.FindAll(".rps-opt").Single(o => o.TextContent.Contains("Tap-to-Phone")).Click();
        SelectClient(cut);
        var dock = Services.GetRequiredService<ShellDockState>();
        await cut.InvokeAsync(() => dock.Current!.Keys!.Single(k => k.IconName == "check").OnClick.InvokeAsync());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".rps-terminal-link")));
        paymentClient.TerminalStatusSequence.Enqueue("Failed");
        var sheet = cut.FindComponent<RecordPaymentSheet>();

        var stop = await cut.InvokeAsync(() => sheet.Instance.CheckTerminalChargeStatusAsync(paymentId, CancellationToken.None));

        Assert.True(stop);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".rps-terminal-link")));
        Assert.Single(cut.FindComponents<RecordPaymentSheet>()); // still open, back to the chooser
        cut.WaitForAssertion(() => Assert.Contains("declined", cut.Find(".flow-inline-message-error").TextContent));
    }

    private static void SelectClient(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        // Scoped to .flow-client-picker: FeedPage's OWN toolbar also has a "Search" button
        // (FlowFeedToolbar's expand-search), which an unscoped lookup matches FIRST and clicks instead.
        var picker = cut.Find(".flow-client-picker");
        picker.QuerySelectorAll("button").First(b => b.TextContent.Contains("Search", StringComparison.OrdinalIgnoreCase)).Click();
        cut.WaitForAssertion(() => Assert.Contains(PayerClient.LastName, cut.Markup, StringComparison.Ordinal));
        // #6184 — FlowClientPicker's results are washi list-rows (.fep-result) now, not FlowDataGrid <tr>s.
        var row = cut.FindAll(".fep-result").First(r => r.TextContent.Contains(PayerClient.LastName, StringComparison.Ordinal));
        row.QuerySelector(".fep-result-btn")!.Click();
    }

    [Fact]
    public async Task DockAcceptKey_WhenAcceptFails_ShowsLocalizedErrorInTheSheet_ItemStays()
    {
        var item = Item("Vinyasa drop-in", 15000);
        var store = new PaymentsOnlyFeedStore([item]);
        var paymentClient = new FakePaymentClient(acceptException: new InvalidOperationException("payments.already_accepted"));

        var cut = RenderFeed(store, paymentClient);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".lr-open")));
        cut.Find(".lr-open").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<PaymentDetail>()));
        cut.Find(".pd-opt").Click();

        var dock = Services.GetRequiredService<ShellDockState>();
        var acceptKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        await cut.InvokeAsync(() => acceptKey.OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.Single(cut.FindComponents<PaymentDetail>()); // sheet stays open with the error
        Assert.Single(cut.FindAll(".fd .fd-item"));         // the payment is still pending
    }

    // #6441 — the pending-online sheet's own bounded poll settling while the sheet stays open: unlike
    // Accept/Settle above, this row update is never host-initiated, and the sheet must NOT close — the
    // whole point is a host at the desk seeing the row flip to its settled shape untouched. Drives
    // PaymentDetail's own poll tick directly (CheckLiveStatusAsync, internal — InternalsVisibleTo) instead
    // of waiting on the real PeriodicTimer.
    [Fact]
    public async Task PendingOnlinePayment_SettlesViaLivePoll_SheetStaysOpen_RowUpdatesInPlace()
    {
        using var culture = UiCultureScope.Use("uk");
        var paymentId = Guid.NewGuid();
        var pending = new PaymentFeedItem(new PaymentDto(
            paymentId, $"order-{Guid.NewGuid():N}", Guid.Empty, 40000,
            "Checkout", "Pending", DateTimeOffset.UtcNow,
            null, null, null, "Daria Koval", null, null, null, null, null, "Charge", "LiqPay"));
        var store = new PaymentsOnlyFeedStore([pending]);
        var paymentClient = new FakePaymentClient
        {
            NextStatus = pending.Payment with { Status = "Completed", CompletedAt = DateTimeOffset.UtcNow },
        };

        var cut = RenderFeed(store, paymentClient);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".lr-open")));
        Assert.EndsWith("Очікує", cut.Find(".lr-detail").TextContent.Trim());
        cut.Find(".lr-open").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<PaymentDetail>()));
        Assert.NotNull(cut.Find(".pd-wait")); // waiting for the provider — no accept key above the fold

        var detail = cut.FindComponent<PaymentDetail>();
        var stop = await cut.InvokeAsync(() => detail.Instance.CheckLiveStatusAsync(paymentId, CancellationToken.None));

        Assert.True(stop);
        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindComponents<PaymentDetail>()); // sheet stayed open, no manual reload
            Assert.Empty(cut.FindAll(".pd-wait"));               // no longer waiting
            Assert.DoesNotContain("Очікує", cut.Find(".lr-detail").TextContent); // row updated in place
        });
        Assert.DoesNotContain(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName == "check");
    }

    // #11682 — the row of a payment owed back names what is still to go back; a returned part is not owed twice. A settled row keeps its own amount whatever went back from it.
    [Theory]
    [InlineData("RefundOwed", 30000, 10000, "200")]
    [InlineData("RefundOwed", 30000, 0, "300")]
    [InlineData("Completed", 30000, 10000, "300")]
    public void TheRowsFigure_IsWhatIsStillOwed_ForAPaymentOwedBack(string status, long amount, long returned, string expected)
    {
        var item = new PaymentFeedItem(new FlowOS.Modules.Payments.Application.Queries.PaymentDto(
            Guid.NewGuid(), $"order-{Guid.NewGuid():N}", Guid.Empty, amount,
            "Абонемент 8 занять", status, ListRowDay,
            null, null, null, "Daria Koval", null, null, null, null, null, "Charge", ReturnedKopecks: returned));

        var listRow = ((IEventFeedItem)item).ListRow!;
        Assert.Contains(expected, listRow.Amount!.Replace("\u00a0", string.Empty).Replace(" ", string.Empty));
        Assert.Contains(expected, ((IFeedItem)item).Title.Replace("\u00a0", string.Empty).Replace(" ", string.Empty));
    }

    private static PaymentFeedItem Item(string description, long amountKopecks) =>
        Item(description, amountKopecks, "Pending", DateTimeOffset.UtcNow);

    private static PaymentFeedItem Item(string description, long amountKopecks, string status, DateTimeOffset createdAt) => new(
        new FlowOS.Modules.Payments.Application.Queries.PaymentDto(
            Guid.NewGuid(), $"order-{Guid.NewGuid():N}", Guid.Empty, amountKopecks,
            description, status, createdAt,
            null, null, null, "Daria Koval", null, null, null, null, null, "Charge"));

    // #6239 — a store that also answers GetRingCountsAsync, for the badge-refresh regression tests above.
    // Outstanding is a field the test flips itself (mirrors FeedPageRingCountTests.CountedRingFeedStore's
    // Queued) — independent of `items`, because the real bug was the PAGE never re-asking after a mutation,
    // not the store's own count going stale.
    private sealed class CountedPaymentsFeedStore(IReadOnlyList<IEventFeedItem> items) : IActiveFeedStore
    {
        public int Outstanding { get; set; } = items.Count;

        public int CountsAsked { get; private set; }

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([.. items]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
            new FeedGroup(FeedGroupPolicy.PaymentsId, "Feed.GroupPayments", AllowsCreate: false, FeedRole.Payments,
                (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([.. items])),
        ]);

        public Task<IReadOnlyDictionary<string, int?>> GetRingCountsAsync(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> groupIds)
        {
            CountsAsked++;
            return Task.FromResult<IReadOnlyDictionary<string, int?>>(Outstanding > 0
                ? new Dictionary<string, int?> { [FeedGroupPolicy.PaymentsId] = Outstanding }
                : new Dictionary<string, int?>());
        }
    }

    // #3478 — the cell's two kinds (payments + debts) both arrive as IEventFeedItem, so the fake store
    // must carry the interface rather than the payment type: typing it to PaymentFeedItem would make a debt
    // row unrepresentable in a test of the very list that has to show one.
    // #7354 (D18-H4..H6, board RentLedger) — «Оплати → Оренда»: the host's second view of the cell. The head says what is due and what the month brought, «Потребує дії» holds the
    // charges still due with the pill «Отримано», and the history ends in a word, a struck sum or a terracotta detail.
    private static readonly DateTimeOffset RentDay = new(2026, 11, 4, 12, 0, 0, TimeSpan.Zero);

    private static RentChargeDto RentCharge(string status, long kopecks, string payer, DateTimeOffset about, bool late = false) =>
        new(Guid.NewGuid(), TenantGuid, string.Empty, "Practitioner", Guid.NewGuid(), payer, "occ", kopecks, status, about,
            status == "Settled" ? about : null, status == "Waived" ? about : null, status == "Cancelled" ? about : null, null, null, late ? about : null);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderRentView(IReadOnlyList<IEventFeedItem> rentItems, FakeRentLedgerClient rentClient)
    {
        Services.AddSingleton<TimeProvider>(new FixedClock(RentDay));
        return RenderFeed(new PaymentsAndRentFeedStore([], rentItems), new FakePaymentClient(),
            navigateTo: $"/me/feed?group={FeedGroupPolicy.PaymentsId}&view={FeedGroupPolicy.ViewRent}", rentClient: rentClient);
    }

    private static IReadOnlyList<IEventFeedItem> RentLedgerItems() =>
    [
        new RentLedgerSummaryItem(102_500, 430_000, 2026, 11),
        new RentLedgerRowItem(RentCharge("Due", 50_000, "Ірина К.", RentDay.AddDays(-1))),
        new RentLedgerRowItem(RentCharge("Settled", 60_000, "Олег Т.", RentDay.AddDays(-3))),
        new RentLedgerRowItem(RentCharge("Waived", 40_000, "Ніна С.", RentDay.AddDays(-4))),
        new RentLedgerRowItem(RentCharge("Cancelled", 25_000, "Остап Г.", RentDay.AddDays(-5))),
        new RentLedgerRowItem(RentCharge("Settled", 35_000, "Марта В.", RentDay.AddDays(-6), late: true)),
    ];

    [Fact]
    public void RentView_ShowsTheHead_TheDueChargeWithItsPill_AndTheHistoryWords()
    {
        using var culture = UiCultureScope.Use("uk");
        var cut = RenderRentView(RentLedgerItems(), new FakeRentLedgerClient());

        Assert.Equal(AdminMoneyDisplay.FormatCompact(102_500), cut.Find("[data-testid=rent-ledger-due]").TextContent.Trim());
        Assert.Equal(AdminMoneyDisplay.FormatCompact(430_000), cut.Find("[data-testid=rent-ledger-received]").TextContent.Trim());
        Assert.Contains("Листопад", cut.Find("[data-testid=rent-ledger-head]").TextContent);
        Assert.Equal("1", cut.Find("[data-testid=needs-action-group] .fd-group-count").TextContent.Trim());
        Assert.Equal("Отримано", cut.Find(".lr-pill").TextContent.Trim());
        Assert.Contains("Ірина К.", cut.Find(".lr--lead").TextContent);
        // #12450 — the name and the sum are two parts, so a long name is cut and the sum is not.
        Assert.Equal("Ірина К.", cut.Find(".lr--lead .lr-name-cut").TextContent);
        Assert.Equal(" · " + AdminMoneyDisplay.FormatCompact(50_000), cut.Find(".lr--lead .lr-sum-whole").TextContent);
        Assert.Equal("безкоштовно", cut.Find(".lr-word").TextContent.Trim());
        Assert.Contains("скасовано вчасно", cut.Markup);
        Assert.Single(cut.FindAll(".lr-amount--struck"));
        Assert.Equal("пізнє скасування", cut.Find(".lr-detail--alert").TextContent.Trim());
    }

    [Fact]
    public void RentView_PillMarksTheChargeReceived_ThroughTheClient()
    {
        using var culture = UiCultureScope.Use("uk");
        var rentClient = new FakeRentLedgerClient();
        var items = RentLedgerItems();
        var cut = RenderRentView(items, rentClient);

        cut.Find(".lr-pill").Click();

        cut.WaitForAssertion(() => Assert.Equal([items.OfType<RentLedgerRowItem>().First(r => r.Asking).Charge.Id], rentClient.Settled));
    }

    // #13165 (board RentLedger) — the month's figure is a door: the press opens the summary of THAT month of THIS space, and a charge opened after it takes its place.
    [Fact]
    public void RentView_TheMonthFigure_OpensTheSummaryOfThatMonth()
    {
        using var culture = UiCultureScope.Use("uk");
        var months = NSubstitute.Substitute.For<IRentMonthClient>();
        Services.AddSingleton(months);
        var cut = RenderRentView(RentLedgerItems(), new FakeRentLedgerClient());
        Assert.Empty(cut.FindAll("[data-testid=rent-month]"));
        Assert.StartsWith("Підсумок оренди за листопад, отримано", cut.Find("[name=open-rent-month]").GetAttribute("aria-label"));

        cut.Find("[name=open-rent-month]").Click();

        cut.WaitForAssertion(() => Assert.Equal("Листопад 2026", cut.Find("[data-testid=rent-month-name]").TextContent));
        NSubstitute.SubstituteExtensions.Received(months).GetAsync(new TenantId(TenantGuid), 2026, 11, NSubstitute.Arg.Any<CancellationToken>());

        cut.Find(".lr--lead .lr-open").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".rc-shell")));
        Assert.Empty(cut.FindAll("[data-testid=rent-month]"));
    }

    [Fact]
    public void PaymentsCell_OfAHost_CarriesTheSwitchFromStudentsAndRent()
    {
        using var culture = UiCultureScope.Use("uk");
        var cut = RenderFeed(new PaymentsAndRentFeedStore([Item("Vinyasa drop-in", 15000, "Completed", ListRowDay)], RentLedgerItems()), new FakePaymentClient(),
            navigateTo: $"/me/feed?group={FeedGroupPolicy.PaymentsId}");

        var switchBar = cut.Find(".me-payments-switch");
        Assert.Contains("Від учнів", switchBar.TextContent);
        Assert.Contains("Оренда", switchBar.TextContent);
        Assert.Empty(cut.FindAll("[data-testid=rent-ledger-head]"));
    }

    private sealed class PaymentsAndRentFeedStore(IReadOnlyList<IEventFeedItem> studentItems, IReadOnlyList<IEventFeedItem> rentItems) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([.. studentItems]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
        {
            var students = new FeedGroup(FeedGroupPolicy.PaymentsId, "Feed.ViewPaymentsStudents", false, FeedRole.Payments,
                (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([.. studentItems]), FeedGroupPolicy.ViewStudents);
            var rent = new FeedGroup(FeedGroupPolicy.PaymentsId, "Feed.ViewPaymentsRent", false, FeedRole.RentLedger,
                (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([.. rentItems]), FeedGroupPolicy.ViewRent);
            return Task.FromResult<IReadOnlyList<FeedGroup>>([students with { LabelKey = "Feed.GroupPayments", ViewId = null, SubViews = [students, rent] }]);
        }
    }

    private sealed class FakeRentLedgerClient : IRentChargeClient
    {
        public List<Guid> Settled { get; } = [];

        public Task<IReadOnlyList<RentChargeDto>> GetForLandlordAsync(TenantId landlordTenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<RentChargeDto>>([]);

        public Task<RentLedgerDto> GetLedgerAsync(TenantId landlordTenantId, CancellationToken cancellationToken)
            => Task.FromResult(new RentLedgerDto([], [], 0, 0, 2026, 11));

        public Task<IReadOnlyList<RentChargeDto>> GetForPractitionerAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<RentChargeDto>>([]);

        public Task<RentUseSummary> GetUseForLeaseAsync(TenantId landlordTenantId, FlowOS.Modules.Leasing.Domain.HostLeases.HostLeaseId leaseId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<RentChargeDto> SettleAsync(TenantId landlordTenantId, FlowOS.Modules.Leasing.Domain.RentCharges.RentChargeId id, CancellationToken cancellationToken)
        {
            Settled.Add(id.Value);
            return Task.FromResult(RentCharge("Settled", 50_000, "Ірина К.", RentDay));
        }

        public Task<RentChargeDto> WaiveAsync(TenantId landlordTenantId, FlowOS.Modules.Leasing.Domain.RentCharges.RentChargeId id, string reasonCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class PaymentsOnlyFeedStore(IReadOnlyList<IEventFeedItem> items) : IActiveFeedStore
    {
        public TimeSpan AskedSpan { get; private set; }

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([.. items]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => Task.FromResult<IReadOnlyList<FeedGroup>>([
            new FeedGroup(FeedGroupPolicy.PaymentsId, "Feed.GroupPayments", AllowsCreate: false, FeedRole.Payments,
                (from, to) =>
                {
                    AskedSpan = to - from;
                    return Task.FromResult<IReadOnlyList<IEventFeedItem>>([.. items]);
                }),
        ]);
    }

    // #5175 — mirrors BookingPageTests.ConnectedOptionalPayments: a studio with one live Connected rail.
    // Defaults to LiqPay; pass PrivatBankTerminal to exercise the "connected but not IsOnline" shape.
    private sealed class ConnectedOnlineRail(PaymentProvider connected = PaymentProvider.LiqPay) : IPaymentProviderConnectionsClient
    {
        public Task<bool> IsProAsync(PaymentsSubject subject, CancellationToken cancellationToken) => Task.FromResult(true);

        public Task<IReadOnlyList<PaymentProviderConnectionDto>> GetConnectionsAsync(PaymentsSubject subject, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PaymentProviderConnectionDto>>([
                new PaymentProviderConnectionDto(
                    Guid.NewGuid(), connected.ToString(), "Connected", 1,
                    null, null, Guid.NewGuid(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null)
            ]);

        public Task<PaymentTimingPolicy> GetPaymentTimingPolicyAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult(PaymentTimingPolicy.Optional);

        public Task<PaymentsAdminResult> ConnectAsync(PaymentsSubject subject, PaymentProvider provider, string credential, Guid connectedByUserId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PaymentsAdminResult> RotateAsync(PaymentsSubject subject, PaymentProvider provider, string newCredential, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        // #6427 — MonobankTerminal's own connect/rotate; none of these fakes exercise it.
        public Task<PaymentsAdminResult> ConnectMonobankTerminalAsync(PaymentsSubject subject, string merchantToken, Guid connectedByUserId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PaymentsAdminResult> RotateMonobankTerminalAsync(PaymentsSubject subject, string merchantToken, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PaymentsAdminResult> UpdatePayoutAsync(PaymentsSubject subject, PaymentProvider provider, string maskedAccountDisplay, string? recipientDisplayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PaymentsAdminResult> DisconnectAsync(PaymentsSubject subject, PaymentProvider provider, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PaymentsAdminResult> SetPaymentTimingPolicyAsync(Guid tenantId, PaymentTimingPolicy policy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<TrialClassPolicyResult> GetTrialClassPolicyAsync(Guid tenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PaymentsAdminResult> SetTrialClassPolicyAsync(Guid tenantId, bool enabled, TrialPricingMode mode, long? discountedPriceKopecks, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    // #6224 — the event+roster payer-mode test double for FlowSlotPicker's own dependency. Only
    // GetSlotsAsync is functional (mirrors CreateBookingPageTests' identically-shaped fake); every other
    // member is unused by RecordPaymentSheet's event+roster path and throws.
    private sealed class FakeScheduleAdminClient : IScheduleAdminClient
    {
        public List<ScheduleSlotDto> Slots { get; } = [];

        public Task<PagedResult<ScheduleSlotDto>> GetSlotsAsync(TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken)
            => Task.FromResult(new PagedResult<ScheduleSlotDto>(Slots, Slots.Count, page, pageSize));
        public Task<IReadOnlyList<HallDto>> GetHallsAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HallDto>>([]);
        public Task<Guid> CreateSlotDraftAsync(TenantId? tenantId, string title, PlatformActorId? createdByActorId, DateTimeOffset? startUtc, DateTimeOffset? endUtc, int? capacity, string? discipline, Guid? hallId, Guid? instructorId, long? priceKopecks, string? description, ClassFormat format, string? meetingLink, CancellationToken cancellationToken, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, FlowOS.Modules.Scheduling.Domain.ValueObjects.PlannedLeasedHall? rentedHall = null, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> CreateSlotSeriesDraftAsync(TenantId? tenantId, string title, PlatformActorId? createdByActorId, DateTimeOffset startUtc, DateTimeOffset endUtc, RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, int? capacity, string? discipline, Guid? hallId, Guid? instructorId, long? priceKopecks, string? description, ClassFormat format, string? meetingLink, CancellationToken cancellationToken, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, IReadOnlyList<DateTimeOffset>? explicitStartsUtc = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null) => throw new NotSupportedException();

        public Task<ScheduleSlotDto> CreateSlotAsync(TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, ScheduleEventType eventType = ScheduleEventType.Class, bool openForBooking = true, PlatformActorId? createdByActorId = null, bool byInvitation = false, ClassFormat format = ClassFormat.InPerson, string? meetingLink = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlotDto>> CreateVenuelessSeriesAsync(PlatformActorId createdByActorId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, FlowOS.Modules.Scheduling.Domain.ValueObjects.RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, string discipline, string? location, FlowOS.BuildingBlocks.Domain.Geo.GeoCoordinates? geoLocation, long? priceKopecks, string? description, CancellationToken ct, FlowOS.BuildingBlocks.Domain.Online.ClassFormat format = FlowOS.BuildingBlocks.Domain.Online.ClassFormat.InPerson, string? meetingLink = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, IReadOnlyList<DateTimeOffset>? explicitStartsUtc = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> CreateVenuelessSlotAsync(PlatformActorId createdByActorId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, string discipline, string? location, FlowOS.BuildingBlocks.Domain.Geo.GeoCoordinates? geoLocation, long? priceKopecks, string? description, CancellationToken cancellationToken, ScheduleEventType eventType = ScheduleEventType.Class, bool byInvitation = false, FlowOS.BuildingBlocks.Domain.Online.ClassFormat format = FlowOS.BuildingBlocks.Domain.Online.ClassFormat.InPerson, string? meetingLink = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null)
            => throw new NotSupportedException();
        public Task<SlotEditDto?> GetSlotForEditAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        // #6523 — venue-less counterparts, added to the interface alongside their tenant-scoped siblings
        // above; unused by this fake's own callers (RecordPaymentSheet's event+roster path) exactly like
        // every other NotSupportedException member here.
        public Task<SlotEditDto?> GetVenuelessSlotForEditAsync(PlatformActorId actorId, Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ScheduleSlotDto> UpdateSlotAsync(TenantId tenantId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, ScheduleEventType? eventType = null, FlowOS.Modules.Scheduling.Application.Commands.MinBookingsEdit? minBookings = null, bool? confidential = null, IReadOnlyList<string>? audiences = null, string? whatToBring = null, string? location = null, IReadOnlyList<WizardPart>? parts = null)
            => throw new NotSupportedException();
        public Task<SeriesEditResult> UpdateSlotSeriesAsync(TenantId tenantId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string? discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, FlowOS.Modules.Scheduling.Application.Commands.MinBookingsEdit? minBookings = null, bool? confidential = null, IReadOnlyList<string>? audiences = null, string? whatToBring = null, string? location = null, IReadOnlyList<WizardPart>? parts = null) => throw new NotSupportedException();

        public Task<ScheduleSlotDto> UpdateVenuelessSlotAsync(PlatformActorId actorId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, string discipline, long? priceKopecks, string? description, CancellationToken cancellationToken, bool? confidential = null, IReadOnlyList<string>? audiences = null, FlowOS.Modules.Scheduling.Application.Commands.MinBookingsEdit? minBookings = null, string? whatToBring = null, string? location = null, IReadOnlyList<WizardPart>? parts = null)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlotDto>> CreateSlotSeriesAsync(TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, bool openForBooking = true, PlatformActorId? createdByActorId = null, ClassFormat format = ClassFormat.InPerson, string? meetingLink = null, IReadOnlyList<DateTimeOffset>? explicitStartsUtc = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null)
            => throw new NotSupportedException();
        public Task<ScheduleSlotDto> OpenOwnSlotAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid slotId, CancellationToken ct, Guid? copiedFromSlotId = null) => throw new NotSupportedException();
        public Task DiscardOwnDraftAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task DeleteDraftAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId? tenantId, FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId? actorId, Guid slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> PlaceDraftInLeasedHallAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid slotId, FlowOS.BuildingBlocks.Domain.Tenancy.TenantId studioTenantId, Guid hallId, CancellationToken ct) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> OpenSlotAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ScheduleSlotDto> SetSlotIncludeInPublicFeedAsync(TenantId tenantId, Guid slotId, bool includeInPublicFeed, CancellationToken ct) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> PauseSlotAsync(TenantId tenantId, Guid slotId, DateTimeOffset resumeAtUtc, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> ResumeSlotAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> CancelVenuelessSlotAsync(PlatformActorId actorId, Guid slotId, string reasonCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClassAvailabilityDto?> GetAvailabilityAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult<ClassAvailabilityDto?>(null);
        public Task<IReadOnlyList<ScheduleSlotDto>> GetSlotsInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ScheduleSlotDto>>([]);
        public Task<string> UploadSlotCoverImageAsync(TenantId tenantId, string contentType, Stream stream, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ScheduleImportResult> ParseIcsImportAsync(TenantId tenantId, string icsText, string studioTimeZoneId, DateOnly from, DateOnly until, int defaultCapacity, string? defaultDiscipline, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ScheduleImportResult> ParseImportAsync(TenantId tenantId, string rawInput, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleImportConfirmRowResult>> ConfirmImportAsync(IReadOnlyList<ScheduleImportConfirmRow> rows, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<bool> HasPractitionerUnavailableConflictAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult(false);
        public Task<SlotHostDetailDto?> GetSlotHostDetailAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult<SlotHostDetailDto?>(null);
    }

    // #6224 — mirrors EventDetailPageTests.FakeSignUpListClient exactly (private to that file too):
    // returns a fixed view regardless of slotId/viewer, since these tests are exercising
    // RecordPaymentSheet's own consumption of the roster, not SignUpListClient's real visibility gate.
    private sealed class FakeSignUpListClient(SignUpListView? view) : ISignUpListClient
    {
        public Task<SignUpListView?> GetAsync(Guid slotId, ClaimsPrincipal viewer, CancellationToken cancellationToken)
            => Task.FromResult(view);
    }

    private sealed class FakePaymentClient(Exception? acceptException = null) : IHostPaymentClient
    {
        public PaymentDto? UnconfirmedAttempt { get; init; }

        public Task<PaymentDto?> GetUnconfirmedRefundAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken)
            => Task.FromResult(UnconfirmedAttempt);

        // #6424 — the T2P method's own controllable fake surface. StartTerminalChargeException lets a test
        // simulate a domain refusal the same way `acceptException` already does for AcceptAsync.
        public bool HasTerminalRail { get; set; }
        public HostTerminalChargeResult? NextTerminalCharge { get; set; }
        public Exception? StartTerminalChargeException { get; set; }
        public long? LastTerminalChargeAmount { get; private set; }
        public Queue<string?> TerminalStatusSequence { get; } = new();

        public Task<bool> HasTerminalRailAsync(Guid tenantId, CancellationToken cancellationToken) => Task.FromResult(HasTerminalRail);

        public Task<HostTerminalRefundResult> StartTerminalRefundAsync(
            Guid tenantId, Guid paymentId, string reason, string callbackUrlBase, string? returnUrlBase, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<HostTerminalChargeResult> StartTerminalChargeAsync(
            Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description,
            string callbackUrlBase, string? returnUrlBase, string? clientDisplayName, CancellationToken cancellationToken)
        {
            LastTerminalChargeAmount = amountKopecks;
            if (StartTerminalChargeException is not null) throw StartTerminalChargeException;
            return Task.FromResult(NextTerminalCharge ?? throw new InvalidOperationException("NextTerminalCharge not set"));
        }

        public Task<string?> GetTerminalChargeStatusAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken)
            => Task.FromResult(TerminalStatusSequence.Count > 0 ? TerminalStatusSequence.Dequeue() : null);

        public bool AcceptCalled { get; private set; }
        public Guid? LastAcceptTenantId { get; private set; }
        public Guid? LastAcceptPaymentId { get; private set; }
        public bool RecordCalled { get; private set; }
        public Guid? LastRecordTenantId { get; private set; }
        public Guid? LastRecordClientId { get; private set; }
        public long? LastRecordAmountKopecks { get; private set; }

        // #2479 — the cell loads a window (every status), not the pending-only list.
        public Task<IReadOnlyList<HostPaymentView>> GetInWindowAsync(
            Guid tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => GetPendingAsync(tenantId, cancellationToken);

        public Task<IReadOnlyList<HostPaymentView>> GetPendingAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HostPaymentView>>([]);

        public Task<HostPaymentView?> GetAsync(Guid tenantId, Guid paymentId, PlatformActorId viewer, CancellationToken cancellationToken)
            => Task.FromResult<HostPaymentView?>(null);

        // #6441 — the live-poll integration test's scripted next read: what PaymentDetail's own poll sees
        // once the provider settles the checkout.
        public PaymentDto? NextStatus { get; set; }

        public Exception? StatusException { get; init; }

        public Task<PaymentDto?> GetStatusAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken)
            => StatusException is null ? Task.FromResult(NextStatus) : Task.FromException<PaymentDto?>(StatusException);
        public Task<Guid> RecordCompAsync(Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description, string? clientDisplayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<HostDebtView>> GetOutstandingInWindowAsync(Guid tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HostDebtView>>([]);

        public Task<IReadOnlyList<HostCreditView>> GetOverSettledAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HostCreditView>>([]);


        public Task<Guid> RecordOfflineAsync(Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description, string method, string? clientDisplayName, CancellationToken cancellationToken)
        {
            RecordCalled = true;
            LastRecordTenantId = tenantId;
            LastRecordClientId = clientId;
            LastRecordAmountKopecks = amountKopecks;
            return Task.FromResult(Guid.NewGuid());
        }

        public Task AcceptAsync(Guid tenantId, Guid paymentId, string method, CancellationToken cancellationToken)
        {
            AcceptCalled = true;
            LastAcceptTenantId = tenantId;
            LastAcceptPaymentId = paymentId;
            if (acceptException is not null) throw acceptException;
            return Task.CompletedTask;
        }

        public Task RefundManuallyAsync(Guid tenantId, Guid paymentId, string reason, string actorId,
            string providerTransactionReference, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task RecordRefundAsync(
            Guid tenantId, Guid orderId, long amountKopecks, string reason, string actorId, CancellationToken cancellationToken)
            => Task.CompletedTask;

        // #8757 — «Нагадати» on a debt row: records who was reminded about which order, and can be told to refuse the way the domain does.
        public List<string> Reminded { get; } = [];
        public Exception? RemindException { get; set; }

        public Task RemindAsync(Guid tenantId, string subjectRef, PlatformActorId requestedBy, CancellationToken cancellationToken)
        {
            if (RemindException is not null) throw RemindException;
            Reminded.Add(subjectRef);
            return Task.CompletedTask;
        }
        public Task<HostSettleRefund> SettleRefundAsync(
            Guid tenantId, Guid paymentId, long? amountKopecks, string reason, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class NullFeedAssistProvider : IFeedAssistProvider
    {
        public FeedAssistSet? GetAssist(FeedRole role, string feedGroupId, FeedAssistContext context, FeedEmptyReason reason = FeedEmptyReason.Unknown) => null;
    }

    private sealed class NullStudentClient : IStudentClient
    {
        public Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<StudentProfileDto?>(null);

        public Task<StudentProfileDto> SetDisciplinePreferencesAsync(
            PlatformActorId actorId, string displayName, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<StudentProfileDto> SetLocationAsync(
            PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<StudentProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(
            PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudentFeedItemDto>>([]);
    }
}
