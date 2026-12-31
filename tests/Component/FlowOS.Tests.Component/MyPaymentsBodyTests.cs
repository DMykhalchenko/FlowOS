// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #11061 layer 2 — «Мої оплати»: the list by month (boards MyPayments, MyPaymentsEmpty), the debt row, «Показати раніше», and the sheet (MyPaymentDetail, MyPaymentDetailRefund). Component tests
// render the English copy.
public sealed class MyPaymentsBodyTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Space = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid Teacher = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    private readonly FakePaymentHistoryClient _client = new();
    private readonly FakeShopOrderClient _orders = new();

    public MyPaymentsBodyTests()
    {
        JSInterop.Setup<bool>("flowosIsNarrow").SetResult(true);
        var clock = new PinnedClock(Now);
        Services.AddSingleton<TimeProvider>(clock);
        Services.AddSingleton(new StudioTime(new ConfigurationBuilder().Build(), clock));
        Services.AddSingleton<IStudentPaymentHistoryClient>(_client);
        Services.AddSingleton<IStudentShopOrderClient>(_orders);
        foreach (var module in new[] { "sheet-swipe", "sheet-focus" })
            JSInterop.SetupModule($"./js/{module}.js?v={FlowOS.Web.AssetVersion.Current}").Mode = JSRuntimeMode.Loose;
    }

    private static StudentPaymentRowDto Paid(string what, DateTimeOffset at, string provider = "LiqPay", long kopecks = 35_000, PersonPaymentStatus status = PersonPaymentStatus.Paid,
        string? method = null, string? reason = null, DateTimeOffset? refundedAt = null, bool teacher = false, string payee = "Простір Дихання", string? digits = null) =>
        new(StudentPaymentRowKind.Payment, Guid.NewGuid(), at, what, Space, payee, teacher, teacher ? Teacher : null, provider, method, kopecks, status, refundedAt, reason, Guid.NewGuid(), null, digits);

    private static StudentPaymentHistoryPage PageOf(DateOnly? earlier, params StudentPaymentRowDto[] rows) =>
        new(rows.GroupBy(r => new DateOnly(r.AtUtc.Year, r.AtUtc.Month, 1)).OrderByDescending(g => g.Key).Select(g => new StudentPaymentMonth(g.Key, g.ToList())).ToList(), earlier, []);

    [Fact]
    public void NoPayments_ShowsTheEmptyState_AndNoKey()
    {
        _client.First = PageOf(null);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("No payments yet", Text(cut));
            Assert.Contains("Payments for classes, memberships and orders will appear here", Text(cut));
            Assert.Empty(cut.FindAll("button.mp-row"));
            Assert.Empty(cut.FindAll("[data-action='earlier']"));
        });
    }

    [Fact]
    public void Rows_AreGroupedByMonth_WithTheirCount_AndSayWhoWasPaidAndHow()
    {
        _client.First = PageOf(null,
            Paid("Вечірня віньяса", new(2026, 11, 18, 15, 0, 0, TimeSpan.Zero)),
            Paid("Yin", new(2026, 11, 9, 18, 0, 0, TimeSpan.Zero), provider: "", method: "cash", teacher: true, payee: "Марія Бондар"),
            Paid("Mat Pilates", new(2026, 10, 28, 15, 0, 0, TimeSpan.Zero)));

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var heads = cut.FindAll(".mp-head").Select(h => h.TextContent).ToList();
            Assert.Equal(["November2", "October1"], heads);
            var first = cut.FindAll("button.mp-row")[0].TextContent;
            Assert.Contains("18", first);
            Assert.Contains("Вечірня віньяса", first);
            Assert.Contains("Простір Дихання · card", first);
            Assert.Contains("paid", first);
            Assert.Contains("Марія Бондар · cash", cut.FindAll("button.mp-row")[1].TextContent);
        });
    }

    [Fact]
    public void ARefundedPayment_IsStruckThrough_AndABeingRefundedOneSaysSo()
    {
        _client.First = PageOf(null,
            Paid("Yin", new(2026, 11, 9, 18, 0, 0, TimeSpan.Zero), status: PersonPaymentStatus.Refunded, kopecks: 30_000),
            Paid("Mat Pilates", new(2026, 11, 3, 15, 0, 0, TimeSpan.Zero), status: PersonPaymentStatus.BeingRefunded, kopecks: 40_000));

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var rows = cut.FindAll("button.mp-row");
            Assert.NotNull(rows[0].QuerySelector(".mp-sum--struck"));
            Assert.Contains("refunded", rows[0].TextContent);
            Assert.NotNull(rows[1].QuerySelector(".mp-status--rose"));
            Assert.Contains("being refunded", rows[1].TextContent);
            Assert.Null(rows[1].QuerySelector(".mp-sum--struck"));
        });
    }

    // D52-X39c (board MyPaymentsGift) — an unactivated gift is a link to «Подарунок готовий»; once there is nothing to open, the row is an ordinary payment named as the gift.
    [Fact]
    public void AGift_IsNamedByWhatItGives_AndAnUnactivatedOneOpensIt()
    {
        var open = Paid("Передплата", new(2026, 11, 18, 15, 0, 0, TimeSpan.Zero), kopecks: 240_000)
            with
        { Gift = new StudentPaymentGift("Марія", "Абонемент 8", 8, false, "/s/prostir/buy/p?purchase=x") };
        var spent = Paid("Передплата", new(2026, 11, 9, 15, 0, 0, TimeSpan.Zero))
            with
        { Gift = new StudentPaymentGift("Олег", "Безліміт на місяць", 0, true, null) };
        _client.First = PageOf(null, open, spent);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var link = cut.Find("a.mp-row[data-gift]");
            Assert.Equal("/s/prostir/buy/p?purchase=x", link.GetAttribute("href"));
            Assert.Contains("Gift · 8 classes", link.TextContent);
            Assert.Contains("To: Марія · Простір Дихання · card", link.TextContent);
            Assert.Contains("not activated", link.TextContent);
            var row = Assert.Single(cut.FindAll("button.mp-row")).TextContent;
            Assert.Contains("Gift · Безліміт на місяць", row);
            Assert.Contains("To: Олег", row);
            Assert.Contains("paid", row);
        });
    }

    [Fact]
    public void AClassDrawnFromAMembership_SaysOneClassAndMembership_WithNoAmount()
    {
        var use = new StudentPaymentRowDto(StudentPaymentRowKind.MembershipUse, Guid.NewGuid(), new(2026, 11, 14, 15, 0, 0, TimeSpan.Zero), "Вечірня віньяса", Space, "Простір Дихання", false, null,
            null, null, 0, null, null, null, null, Guid.NewGuid());
        _client.First = PageOf(null, use);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var row = Assert.Single(cut.FindAll("button.mp-row")).TextContent;
            Assert.Contains("1 class", row);
            Assert.Contains("membership", row);
            Assert.DoesNotContain("₴", row);
        });
    }

    [Fact]
    public void ADebt_IsFirst_AndOpensTheClassWherePayingIs()
    {
        var slot = Guid.NewGuid();
        _client.First = new StudentPaymentHistoryPage([], null, [new StudentDebtRowDto(slot, Guid.NewGuid(), "Майстер-клас: стійки", "Простір Дихання", 35_000, Now.AddDays(2))]);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var debt = cut.Find("a.mp-debt");
            Assert.Equal("/me/event/" + slot, debt.GetAttribute("href"));
            Assert.Contains("Debt · 350", debt.TextContent);
            Assert.Contains("Майстер-клас: стійки · Простір Дихання", debt.TextContent);
            Assert.Contains("Pay", debt.TextContent);
        });
    }

    [Fact]
    public void ShowEarlier_LoadsTheNextMonths_AndGoesAwayWhenThereIsNothingOlder()
    {
        _client.First = PageOf(new DateOnly(2026, 10, 1), Paid("Новий", new(2026, 11, 18, 15, 0, 0, TimeSpan.Zero)));
        _client.Earlier = PageOf(null, Paid("Давній", new(2026, 9, 3, 15, 0, 0, TimeSpan.Zero)));

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-action='earlier']")));
        cut.Find("[data-action='earlier']").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(2, cut.FindAll("button.mp-row").Count);
            Assert.Contains("September", Text(cut));
            Assert.Empty(cut.FindAll("[data-action='earlier']"));
        });
        Assert.Equal(new DateOnly(2026, 10, 1), _client.LastBefore);
    }

    [Fact]
    public void AFailedRead_SaysSo_AndRetryReadsAgain()
    {
        _client.Throw = true;

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Contains("Could not load your payments", Text(cut)));

        _client.Throw = false;
        _client.First = PageOf(null, Paid("Вечірня віньяса", new(2026, 11, 18, 15, 0, 0, TimeSpan.Zero)));
        cut.Find("[data-action='retry']").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.mp-row")));
    }

    [Fact]
    public void ARow_OpensItsSheetAsAUrlPlace()
    {
        var row = Paid("Вечірня віньяса", new(2026, 11, 18, 15, 0, 0, TimeSpan.Zero));
        _client.First = PageOf(null, row);

        var cut = RenderBody();
        cut.WaitForAssertion(() => cut.Find("button.mp-row").Click());

        Assert.Contains("payment=" + row.Id, Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void ThePaymentSheet_SaysTheWay_AndOffersTheConversationWithTheSpace()
    {
        var row = Paid("Абонемент · 8 занять", new(2026, 11, 12, 16, 4, 0, TimeSpan.Zero), provider: "Monobank", kopecks: 240_000);
        _client.First = PageOf(null, row);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/payments?payment=" + row.Id);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".fsh-sheet.fsh-sheet--beside-list"));
            var sheet = cut.Find("[data-sheet='payment']").TextContent;
            Assert.Contains("Абонемент · 8 занять", sheet);
            Assert.Contains("Простір Дихання · 12 November", sheet);
            Assert.Contains("paid", sheet);
            Assert.Contains("card · monobank", sheet);
            Assert.Contains("write to the space", sheet);
            Assert.Equal("/me/messages/c/new?space=" + Space, cut.Find("[data-action='write']").GetAttribute("href"));
        });
    }

    // #11072 — «card •• 4417 · monobank» on the sheet, and the same four on a refund in flight, once the provider's four digits are on the payment.
    [Fact]
    public void AMonobankPaymentWithFourDigits_SaysThemOnTheSheet_AndOnAPendingRefund()
    {
        var paid = Paid("Абонемент · 8 занять", new(2026, 11, 12, 16, 4, 0, TimeSpan.Zero), provider: "Monobank", digits: "4417");
        var refunding = Paid("Mat Pilates", new(2026, 11, 3, 15, 0, 0, TimeSpan.Zero), provider: "Monobank", status: PersonPaymentStatus.BeingRefunded, digits: "4417");
        _client.First = PageOf(null, paid, refunding);

        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/payments?payment=" + paid.Id);
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Contains("card •• 4417 · monobank", cut.Find("[data-sheet='payment']").TextContent));

        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/payments?payment=" + refunding.Id);
        cut.WaitForAssertion(() => Assert.Contains("to the card •• 4417, usually 1–3 days", cut.Find("[data-sheet='payment']").TextContent));
    }

    [Theory]
    [InlineData("Monobank", null)]
    [InlineData("LiqPay", "50")]
    [InlineData("Monobank", "50")]
    public void WithoutFourDigits_TheSheetKeepsTheLineItHadBefore(string provider, string? digits)
    {
        var row = Paid("Абонемент · 8 занять", new(2026, 11, 12, 16, 4, 0, TimeSpan.Zero), provider: provider, digits: digits);
        _client.First = PageOf(null, row);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/payments?payment=" + row.Id);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var sheet = cut.Find("[data-sheet='payment']").TextContent;
            Assert.Contains(provider == "LiqPay" ? "card · LiqPay" : "card · monobank", sheet);
            Assert.DoesNotContain("••", sheet);
        });
    }

    [Fact]
    public void ATeachersPaymentSheet_WritesToTheTeacher()
    {
        var row = Paid("Yin", new(2026, 11, 9, 18, 0, 0, TimeSpan.Zero), provider: "", method: "cash", teacher: true, payee: "Марія Бондар");
        _client.First = PageOf(null, row);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/payments?payment=" + row.Id);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("write to the teacher", cut.Find("[data-sheet='payment']").TextContent);
            Assert.Equal("/me/messages/c/new?with=" + Teacher, cut.Find("[data-action='write']").GetAttribute("href"));
        });
    }

    [Fact]
    public void ARefundSheet_SaysWhenAndWhy_ForACashRefund()
    {
        var row = Paid("Yin", new(2026, 11, 9, 18, 0, 0, TimeSpan.Zero), provider: "", method: "cash", status: PersonPaymentStatus.Refunded, kopecks: 30_000,
            reason: "booking.cancelled", refundedAt: new DateTimeOffset(2026, 11, 10, 10, 0, 0, TimeSpan.Zero));
        _client.First = PageOf(null, row);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/payments?payment=" + row.Id);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var sheet = cut.Find("[data-sheet='payment']").TextContent;
            Assert.Contains("refunded", sheet);
            Assert.Contains("10 November · in cash at the studio", sheet);
            Assert.Contains("class cancelled", sheet);
            // Board MyPaymentDetailRefund: the sheet's amount is plain, with the badge; only the list row is struck.
            Assert.Contains("300", cut.Find("[data-sheet='payment'] .mp-sheet-sum").TextContent);
            Assert.Empty(cut.FindAll("[data-sheet='payment'] .mp-sheet-sum--struck"));
            Assert.NotNull(cut.Find("button.mp-row .mp-sum--struck"));
        });
    }

    [Fact]
    public void ARefundInFlightToACard_SaysItUsuallyTakesDays_AndAnUnknownReasonIsLeftOut()
    {
        var row = Paid("Mat Pilates", new(2026, 11, 3, 15, 0, 0, TimeSpan.Zero), status: PersonPaymentStatus.BeingRefunded, reason: "payment.something_unknown");
        _client.First = PageOf(null, row);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/payments?payment=" + row.Id);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var sheet = cut.Find("[data-sheet='payment']").TextContent;
            Assert.Contains("to the card, usually 1–3 days", sheet);
            Assert.DoesNotContain("something_unknown", sheet);
            Assert.DoesNotContain("Reason", sheet);
        });
    }

    // #13383 — board MyPaymentDetailRefundReasons: every stored code of a returned payment has its words. The pairs are written out here, apart from the component's switch.
    [Theory]
    [InlineData("payment.paid_twice", "paid twice")]
    [InlineData("payment.late_settlement_after_failure", "payment arrived after it was declined")]
    [InlineData("payment.merge_duplicate", "records were merged")]
    [InlineData("payment.amount_mismatch", "the amount did not match")]
    [InlineData("payment.settled_after_order_voided", "order voided")]
    [InlineData("payment.settled_after_purchase_cancelled", "purchase cancelled")]
    [InlineData("payment.reversed_by_provider", "returned through the payment service")]
    public void ARefundSheet_SaysTheReasonOfTheCode(string code, string words)
    {
        var row = Paid("Yin", new(2026, 11, 9, 18, 0, 0, TimeSpan.Zero), status: PersonPaymentStatus.Refunded, reason: code, refundedAt: new DateTimeOffset(2026, 11, 10, 10, 0, 0, TimeSpan.Zero));
        _client.First = PageOf(null, row);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/payments?payment=" + row.Id);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var sheet = cut.Find("[data-sheet='payment']").TextContent;
            Assert.Contains("Reason", sheet);
            Assert.Contains(words, sheet);
        });
    }

    // #11064 — the receipt row (board MyPaymentDetail) stands when the server gave its address; for which payments it does is StudentPaymentHistoryClientTests.
    [Theory]
    [InlineData(null)]
    [InlineData("/payments/receipt/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/cccccccc-cccc-cccc-cccc-cccccccccccc")]
    public void TheReceiptRow_LeadsToTheAddressOfTheRow(string? href)
    {
        _client.First = PageOf(null, Paid("Mat Pilates", new(2026, 11, 9, 18, 0, 0, TimeSpan.Zero), provider: "Monobank") with { ReceiptHref = href });
        var cut = RenderBody();
        cut.WaitForElement("button.mp-row").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.NotNull(cut.Find("[data-sheet='payment']"));
            Assert.Equal(href is null ? [] : [href], cut.FindAll("a[data-action='receipt']").Select(l => l.GetAttribute("href")!));
            Assert.All(cut.FindAll("a[data-action='receipt']"), l => Assert.Equal("_blank", l.GetAttribute("target")));
        });
    }

    // #13903 — the app draws the same body and answers for what only it knows: its history, the browser, the end of a session.
    [Fact]
    public void InAHostWithItsOwnHistory_OpeningAndClosing_AreAskedOfIt()
    {
        var row = Paid("Mat Pilates", new(2026, 11, 9, 18, 0, 0, TimeSpan.Zero));
        _client.First = PageOf(null, row);
        var opened = new List<Guid>();
        var closed = 0;
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/me/payments");
        var cut = RenderBody(p => p.Add(b => b.OnOpen, opened.Add).Add(b => b.OnClose, () => closed++));

        cut.WaitForElement("button.mp-row").Click();
        Assert.Equal([row.Id], opened);
        Assert.DoesNotContain("payment=", nav.Uri);

        nav.NavigateTo("/me/payments?payment=" + row.Id);
        cut.WaitForElement(".fsh-scrim").Click();
        Assert.Equal(1, closed);
    }

    [Fact]
    public void InAHostWithNoCheckout_AnOrderIsPaidOnTheWeb_AndTheQuestionBeforeCancellingIsTold()
    {
        _orders.Waiting = [Order()];
        var web = new List<string>();
        var sheets = new List<bool>();
        var cut = RenderBody(p => p.Add(b => b.OnWeb, web.Add).Add(b => b.OnSheet, sheets.Add));

        cut.WaitForElement(".mp-act-pay").Click();
        Assert.Equal(["/me/payments"], web);
        Assert.Empty(_orders.Paid);

        cut.Find(".mp-act-cancel").Click();
        Assert.Equal([true], sheets);
        cut.Find(".mp-cancel-yes").Click();
        cut.WaitForAssertion(() => Assert.Equal([true, false], sheets));
        Assert.Single(_orders.Cancelled);
    }

    [Fact]
    public void AFailureTheHostAnswers_IsNoErrorOnTheScreen()
    {
        _client.Throw = true;
        var told = new List<Exception>();
        var cut = RenderBody(p => p.Add(b => b.OnFailure, e => { told.Add(e); return true; }));

        cut.WaitForAssertion(() => Assert.Single(told));
        Assert.DoesNotContain("role=\"alert\"", cut.Markup);
    }

    [Fact]
    public async Task ReadAgain_ShowsWhatWasPaidOnTheWeb_KeepsTheEarlierMonths_AndSurvivesAFailure()
    {
        _orders.Waiting = [Order()];
        _client.First = PageOf(new(2026, 11, 1), Paid("Yin", new(2026, 11, 9, 18, 0, 0, TimeSpan.Zero)));
        _client.Earlier = PageOf(null, Paid("Old class", new(2026, 9, 9, 18, 0, 0, TimeSpan.Zero)));
        var cut = RenderBody();
        cut.WaitForElement("[data-action='earlier']").Click();
        cut.WaitForAssertion(() => Assert.Contains("Old class", cut.Markup));

        _orders.Waiting = [];
        _client.First = PageOf(new(2026, 11, 1), Paid("New mat", new(2026, 11, 19, 18, 0, 0, TimeSpan.Zero)), Paid("Yin", new(2026, 11, 9, 18, 0, 0, TimeSpan.Zero)));
        await cut.InvokeAsync(() => cut.FindComponent<MyPaymentsBody>().Instance.ReloadAsync());
        Assert.Equal(["New mat", "Yin", "Old class"], new[] { "New mat", "Yin", "Old class" }.Where(w => cut.Markup.Contains(w, StringComparison.Ordinal)));
        Assert.Empty(cut.FindAll(".mp-order"));
        Assert.Empty(cut.FindAll("[data-action='earlier']"));

        _client.Throw = true;
        await cut.InvokeAsync(() => cut.FindComponent<MyPaymentsBody>().Instance.ReloadAsync());
        Assert.Contains("New mat", cut.Markup);
    }

    [Fact]
    public void AMembershipClassSheet_SaysItCameFromTheMembership()
    {
        var use = new StudentPaymentRowDto(StudentPaymentRowKind.MembershipUse, Guid.NewGuid(), new(2026, 11, 14, 15, 0, 0, TimeSpan.Zero), "Вечірня віньяса", Space, "Простір Дихання", false, null,
            null, null, 0, null, null, null, null, Guid.NewGuid());
        _client.First = PageOf(null, use);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/payments?payment=" + use.Id);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var sheet = cut.Find("[data-sheet='payment']").TextContent;
            Assert.Contains("1 class from your membership", sheet);
            Assert.DoesNotContain("₴", sheet);
        });
    }

    // #13380 — board MyPaymentDetail: a paid membership purchase says what it bought and until when.
    [Fact]
    public void AMembershipPurchaseSheet_SaysWhatWasBoughtAndUntilWhen()
    {
        var paid = new StudentPaymentRowDto(StudentPaymentRowKind.Payment, Guid.NewGuid(), new(2026, 11, 12, 16, 4, 0, TimeSpan.Zero), "Абонемент · 8 занять", Space, "Простір Дихання", false, null,
            "Monobank", null, 240_000, PersonPaymentStatus.Paid, null, null, Guid.NewGuid(), null, Purchase: new StudentPaymentPurchase("8 занять", 8, false, new DateOnly(2026, 12, 12)));
        _client.First = PageOf(null, paid);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/me/payments?payment=" + paid.Id);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var sheet = cut.Find("[data-sheet='payment']").TextContent;
            Assert.Contains("8 classes · until 12 Dec", sheet);
        });
    }

    private static string Text(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) => cut.Markup.Length == 0 ? string.Empty : System.Net.WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Replace(cut.Markup, "<[^>]+>", " "));

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderBody(Action<ComponentParameterCollectionBuilder<MyPaymentsBody>>? host = null)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Student"),
            new Claim("platform_actor_id", Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<MyPaymentsBody>(host ?? (_ => { })));
    }

    private sealed class FakePaymentHistoryClient : IStudentPaymentHistoryClient
    {
        public StudentPaymentHistoryPage First { get; set; } = new([], null, []);
        public StudentPaymentHistoryPage Earlier { get; set; } = new([], null, []);
        public bool Throw { get; set; }
        public DateOnly? LastBefore { get; private set; }

        public Task<StudentPaymentHistoryPage> GetAsync(PlatformActorId person, DateOnly? beforeMonth, CancellationToken cancellationToken)
        {
            if (Throw)
                throw new InvalidOperationException("payments.unavailable");
            LastBefore = beforeMonth;
            return Task.FromResult(beforeMonth is null ? First : Earlier);
        }
    }

    private sealed class FakeShopOrderClient : IStudentShopOrderClient
    {
        public IReadOnlyList<StudentShopOrderDto> Waiting { get; set; } = [];
        public StudentShopCheckout Checkout { get; set; } = new(null, "payment.provider_not_connected");
        public string? Refusal { get; set; }
        public List<Guid> Paid { get; } = [];
        public List<Guid> Cancelled { get; } = [];

        public Task<IReadOnlyList<StudentShopOrderDto>> GetWaitingAsync(PlatformActorId person, CancellationToken cancellationToken) => Task.FromResult(Waiting);

        public Task<StudentShopCheckout> PayAsync(PlatformActorId person, Guid tenantId, Guid orderId, string baseUrl, CancellationToken cancellationToken)
        {
            Paid.Add(orderId);
            return Task.FromResult(Checkout);
        }

        public Task<string?> CancelAsync(PlatformActorId person, Guid tenantId, Guid orderId, CancellationToken cancellationToken)
        {
            Cancelled.Add(orderId);
            return Task.FromResult(Refusal);
        }
    }

    private static StudentShopOrderDto Order(bool online = true) =>
        new(Guid.NewGuid(), Space, "Килимок для йоги", "Простір Дихання", 85_000, Now.AddDays(3), online);

    [Fact]
    public void AWaitingOrder_ShowsItsSumItsDate_AndBothKeys()
    {
        _orders.Waiting = [Order()];

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var card = cut.Find(".mp-order");
            Assert.Contains("Order · 850 ₴", card.TextContent);
            Assert.Contains("Awaiting payment until 23 November", card.TextContent);
            Assert.NotNull(card.QuerySelector(".mp-act-pay"));
            Assert.NotNull(card.QuerySelector(".mp-act-cancel"));
        });
    }

    [Theory]
    [InlineData(true, "500 ₴ of 850 ₴ paid")]
    [InlineData(false, "500 ₴ of 850 ₴ paid, the rest at the space")]
    public void APartlyPaidOrder_SaysWhatIsLeftAndPaid_AndNamesNoDate(bool online, string line)
    {
        _orders.Waiting = [Order(online) with { DueKopecks = 35_000, PaidKopecks = 50_000 }];

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var card = cut.Find(".mp-order");
            Assert.Contains("Order · 350 ₴", card.TextContent);
            Assert.Contains(line, card.TextContent);
            Assert.DoesNotContain("23 November", card.TextContent);
            Assert.Equal(online, card.QuerySelector(".mp-act-pay") is not null);
            Assert.NotNull(card.QuerySelector(".mp-act-cancel"));
        });
    }

    [Fact]
    public void AnOrderOfASpaceWithoutACardRail_IsPaidAtTheSpace_WithNoPayKey()
    {
        _orders.Waiting = [Order(online: false)];

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Pay at the space by 23 November", cut.Find(".mp-order").TextContent);
            Assert.Empty(cut.FindAll(".mp-act-pay"));
        });
    }

    [Fact]
    public void Cancelling_AsksFirst_ThenDropsTheCard()
    {
        var order = Order();
        _orders.Waiting = [order];
        var cut = RenderBody();

        cut.WaitForAssertion(() => cut.Find(".mp-act-cancel").Click());
        Assert.Empty(_orders.Cancelled);
        cut.Find(".mp-cancel-yes").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal([order.OrderId], _orders.Cancelled);
            Assert.Empty(cut.FindAll(".mp-order"));
        });
    }

    [Fact]
    public void ARefusedCancel_KeepsTheCard_AndSaysSo()
    {
        _orders.Waiting = [Order()];
        _orders.Refusal = "shop.order_not_cancellable";
        var cut = RenderBody();

        cut.WaitForAssertion(() => cut.Find(".mp-act-cancel").Click());
        cut.Find(".mp-cancel-yes").Click();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".mp-order [role='alert']")));
    }

    [Fact]
    public void ALiqPayCheckout_PutsItsSignedFormOnTheCard()
    {
        var order = Order();
        _orders.Waiting = [order];
        _orders.Checkout = new(new OnlineCheckoutResult(PaymentProvider.LiqPay, Guid.NewGuid(), "data", "sign", null), null);
        JSInterop.SetupModule($"./js/submit-form.js?v={FlowOS.Web.AssetVersion.Current}").Mode = JSRuntimeMode.Loose;
        var cut = RenderBody();

        cut.WaitForAssertion(() => cut.Find(".mp-act-pay").Click());

        cut.WaitForAssertion(() => Assert.Equal("sign", cut.Find(".mp-order form input[name='signature']").GetAttribute("value")));
        Assert.Equal([order.OrderId], _orders.Paid);
    }

    private sealed class PinnedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
