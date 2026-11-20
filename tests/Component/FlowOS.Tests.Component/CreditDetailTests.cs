using System.Globalization;
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Payments;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #5883 — CreditDetail gains one next-move: «Записати повернення», which records the WHOLE credit as
// already returned to the payer. The dock offers «Закрити» plus that key; a refusal re-enables the key
// and shows the localized error; success raises OnRefunded and nothing else.
public sealed class CreditDetailTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();
    private static readonly Guid OrderGuid = Guid.NewGuid();
    private static readonly DateTimeOffset Created = new(2026, 10, 3, 9, 0, 0, TimeSpan.Zero);

    private readonly IHostPaymentClient _client = Substitute.For<IHostPaymentClient>();

    private IRenderedComponent<CreditDetail> RenderDetail(Action? onRefunded = null)
    {
        Services.AddScoped(_ => _client);

        return Render<CreditDetail>(p => p
            .Add(c => c.Credit, new CreditFeedItem(new HostCreditView(
                OrderGuid, "booking-1", Guid.NewGuid(), "Хатха-йога", 30000, 50000, -20000, DateTimeOffset.UtcNow, "Daria Koval")))
            .Add(c => c.TenantId, TenantGuid)
            .Add(c => c.OnRefunded, () => onRefunded?.Invoke()));
    }

    // #6748 — whose credit this is, only where the list spans studios.
    [Fact]
    public void OwningStudio_IsAFirstRow_AndRidesOnTheRowLocation_WhenSet()
    {
        var item = new CreditFeedItem(new HostCreditView(
            OrderGuid, "booking-1", Guid.NewGuid(), "Хатха-йога", 30000, 50000, -20000, DateTimeOffset.UtcNow, "Daria Koval", "Сакура"));
        Services.AddScoped(_ => _client);
        var cut = Render<CreditDetail>(p => p.Add(c => c.Credit, item).Add(c => c.TenantId, TenantGuid));

        var first = cut.Find(".cd-facts .cd-fact");
        Assert.Equal(AdminText.Get("Payments.StudioLabel"), first.QuerySelector(".cd-fact-tx")!.TextContent.Trim());
        Assert.Equal("Сакура", first.QuerySelector(".cd-fact-rt")!.TextContent.Trim());
        Assert.Equal("Сакура", ((IEventFeedItem)item).Location);
    }

    [Fact]
    public void NoOwningStudio_DrawsNoStudioRow()
    {
        var cut = RenderDetail();

        Assert.DoesNotContain(cut.FindAll(".cd-fact-tx"), e => e.TextContent.Trim() == AdminText.Get("Payments.StudioLabel"));
    }

    private DockKey RefundKey() => Assert.Single(
        Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName == "check");

    [Fact]
    public void TheDock_OffersCloseAndTheRefundKey_EnabledOnOpen()
    {
        RenderDetail();

        var keys = Services.GetRequiredService<ShellDockState>().Current!.Keys!;

        Assert.Equal(2, keys.Count);
        Assert.True(RefundKey().Enabled);
    }

    [Fact]
    public async Task TheRefundKey_RecordsTheWholeCredit_ThenRaisesOnRefunded()
    {
        var refunded = false;
        var cut = RenderDetail(() => refunded = true);

        await cut.InvokeAsync(() => RefundKey().OnClick.InvokeAsync());

        await _client.Received(1).RecordRefundAsync(
            TenantGuid, OrderGuid, 20000, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        Assert.True(refunded);
    }

    [Fact]
    public async Task WhenTheDomainRefuses_TheErrorIsLocalized_TheKeyIsReEnabled_AndOnRefundedIsNotRaised()
    {
        var refunded = false;
        _client.RecordRefundAsync(
                Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<long>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("payment.order_not_over_settled")));
        var cut = RenderDetail(() => refunded = true);

        await cut.InvokeAsync(() => RefundKey().OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.DoesNotContain("payment.order_not_over_settled", cut.Markup);
        Assert.False(refunded);
        Assert.True(RefundKey().Enabled);
    }

    // #7486 layer 8d (boards MergeDoublePay / DeskMergeDoublePay) — the merge variant: «350 ₴ двічі», «один запис», the two payments with the later one named the duplicate, and the two keys.
    private IRenderedComponent<CreditDetail> RenderMerge(Func<Task<string?>>? returnOne = null, Func<Task<string?>>? keep = null)
    {
        Services.AddScoped(_ => _client);

        return Render<CreditDetail>(p => p
            .Add(c => c.Credit, new CreditFeedItem(new HostCreditView(
                OrderGuid, "booking-1", Guid.NewGuid(), "Хатха-йога", 35000, 70000, -35000, Created, "Daria Koval")))
            .Add(c => c.TenantId, TenantGuid)
            .Add(c => c.MergePayments, new[]
            {
                new FlowOS.Web.Notifications.ActionItems.MergeDoublePayment(Guid.NewGuid(), 35000, null, "Monobank", new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero), false),
                new FlowOS.Web.Notifications.ActionItems.MergeDoublePayment(Guid.NewGuid(), 35000, "cash", null, new DateTimeOffset(2026, 10, 2, 9, 0, 0, TimeSpan.Zero), true),
            })
            .Add(c => c.MergeReturnOne, returnOne ?? (() => Task.FromResult<string?>(null)))
            .Add(c => c.MergeKeep, keep ?? (() => Task.FromResult<string?>(null))));
    }

    [Fact]
    public void TheMergeVariant_ShowsTheAmountTwice_TheTwoPayments_AndTheDuplicateNamed()
    {
        var cut = RenderMerge();

        Assert.Contains(AdminText.Get("Payments.MergePay.OneRecord"), cut.Find(".cd-badge").TextContent);
        Assert.Contains(AdminText.Get("Payments.MergePay.Twice").Replace("{0}", string.Empty).Trim(), cut.Find(".cd-amount-n").TextContent);
        var rows = cut.FindAll(".cd-facts .cd-fact .cd-fact-tx").Select(e => e.TextContent).ToList();
        Assert.Equal(2, rows.Count);
        Assert.DoesNotContain(AdminText.Get("Payments.MergePay.FromDuplicate"), rows[0]);
        Assert.Contains(AdminText.Get("Payments.MergePay.FromDuplicate"), rows[1]);
    }

    [Fact]
    public async Task TheMergeKeys_AreReturnOneAndKeep_AndEachRunsItsOwnAction()
    {
        var returned = 0;
        var kept = 0;
        var cut = RenderMerge(() => { returned++; return Task.FromResult<string?>(null); }, () => { kept++; return Task.FromResult<string?>(null); });
        var keys = Services.GetRequiredService<ShellDockState>().Current!.Keys!;

        var returnOne = Assert.Single(keys, k => k.Label == AdminText.Get("Payments.MergePay.ReturnOne"));
        var keep = Assert.Single(keys, k => k.Label == AdminText.Get("Payments.MergePay.Keep"));
        await cut.InvokeAsync(() => returnOne.OnClick.InvokeAsync());
        await cut.InvokeAsync(() => keep.OnClick.InvokeAsync());

        Assert.Equal(1, returned);
        Assert.Equal(1, kept);
        Assert.DoesNotContain(keys, k => k.Label == AdminText.Get("Payments.RecordRefund"));
    }

    [Fact]
    public async Task AFailedMergeKey_ShowsItsNotice_AndLeavesBothKeysEnabled()
    {
        var cut = RenderMerge(returnOne: () => Task.FromResult<string?>("Could not return"));
        var returnOne = Assert.Single(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.Label == AdminText.Get("Payments.MergePay.ReturnOne"));

        await cut.InvokeAsync(() => returnOne.OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains("Could not return", cut.Markup));
        Assert.All(Services.GetRequiredService<ShellDockState>().Current!.Keys!.Where(k => k.IconName is "refund" or "check"), k => Assert.True(k.Enabled));
    }

    // #6726 — the sheet grammar: two labelled facts (accrued, received) and the state as ONE outlined badge.
    [Fact]
    public void ShowsAccruedAndReceivedAsLabelledFacts_AndTheOverpaymentBadgeBesideTheAmount()
    {
        var cut = RenderDetail();

        Assert.Equal(2, cut.FindAll(".cd-fact").Count);
        Assert.Equal(AdminText.Get("Payments.CreditAccrued"), cut.FindAll(".cd-fact-tx")[0].TextContent.Trim());
        Assert.Equal(AdminText.Get("Payments.CreditReceived"), cut.FindAll(".cd-fact-tx")[1].TextContent.Trim());

        var amount = cut.Find(".cd-amount");
        Assert.Equal(AdminText.Get("Payments.CreditWord"), Assert.Single(cut.FindAll(".cd-badge")).TextContent.Trim());
        Assert.NotNull(amount.QuerySelector(".cd-badge"));
        Assert.NotNull(amount.QuerySelector(".cd-amount-n"));
    }

    // Boards CreditDetail / DeskCreditDetail: the avatar and the name, the class under it — the day only when the class is known.
    [Fact]
    public void TheHead_IsTheAvatarTheNameAndTheClass()
    {
        var cut = RenderDetail();

        Assert.Equal("DK", cut.Find(".cd-av").TextContent.Trim());
        Assert.Equal("Daria Koval", cut.Find(".cd-name").TextContent.Trim());
        Assert.Equal("Хатха-йога", cut.Find(".cd-head-sub").TextContent.Trim());
    }

    [Fact]
    public void TheHeadSubLine_NamesTheDayOfTheClass_WhenItIsKnown()
    {
        var item = new CreditFeedItem(new HostCreditView(
            OrderGuid, "booking-1", Guid.NewGuid(), "Хатха-йога", 30000, 50000, -20000, Created, "Daria Koval",
            ClassEndUtc: new DateTimeOffset(2026, 10, 4, 12, 0, 0, TimeSpan.Zero)));
        Services.AddScoped(_ => _client);
        var cut = Render<CreditDetail>(p => p.Add(c => c.Credit, item).Add(c => c.TenantId, TenantGuid));

        Assert.StartsWith("Хатха-йога · ", cut.Find(".cd-head-sub").TextContent.Trim());
        Assert.Contains("4", cut.Find(".cd-head-sub").TextContent);
    }

    // The board writes the day in the product's language: «нд, 4 жовт.», not the invariant «Sun, 4 Oct».
    [Fact]
    public void TheHeadSubLine_WritesTheDayInUkrainian_UnderTheUkrainianCulture()
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo("uk-UA");
        try
        {
            var item = new CreditFeedItem(new HostCreditView(
                OrderGuid, "booking-1", Guid.NewGuid(), "Хатха-йога", 30000, 50000, -20000, Created, "Daria Koval",
                ClassEndUtc: new DateTimeOffset(2026, 10, 4, 12, 0, 0, TimeSpan.Zero)));
            Services.AddScoped(_ => _client);
            var cut = Render<CreditDetail>(p => p.Add(c => c.Credit, item).Add(c => c.TenantId, TenantGuid));

            Assert.Equal("Хатха-йога · нд, 4 жовт.", cut.Find(".cd-head-sub").TextContent.Trim());
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    private (IRenderedComponent<CascadingValue<Task<AuthenticationState>>> Cut, PlatformActorId Viewer) RenderWithViewer()
    {
        Services.AddScoped(_ => _client);
        var viewer = PlatformActorId.New();
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(FlowClaimTypes.PlatformActorId, viewer.Value.ToString())], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<CreditDetail>(p => p
                .Add(c => c.Credit, new CreditFeedItem(new HostCreditView(
                    OrderGuid, "booking-1", Guid.NewGuid(), "Хатха-йога", 30000, 50000, -20000, Created, "Daria Koval")))
                .Add(c => c.TenantId, TenantGuid)));

        return (cut, viewer);
    }

    // The reach row is the payer's contact, fetched by the sheet itself as the viewer (the disclosure audit is written by that read).
    [Fact]
    public void TheReachRow_DrawsThePhoneTheMailAndTheCard_WhenTheClientHoldsThem()
    {
        var clientId = Guid.NewGuid();
        _client.GetOrderContactAsync(TenantGuid, OrderGuid, Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(new HostClientContact(clientId, "+380501112233", "daria@example.com"));

        var (cut, viewer) = RenderWithViewer();

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".cd-reach-btn").Count));
        Assert.Equal("tel:+380501112233", cut.FindAll(".cd-reach-btn")[0].GetAttribute("href"));
        Assert.Equal("mailto:daria@example.com", cut.FindAll(".cd-reach-btn")[1].GetAttribute("href"));
        Assert.Equal($"/admin/crm/{clientId}", cut.FindAll(".cd-reach-btn")[2].GetAttribute("href"));
        Assert.Equal(AdminText.Get("Payments.ContactLabel"), cut.Find(".cd-reach-tx").TextContent.Trim());
        _ = _client.Received(1).GetOrderContactAsync(TenantGuid, OrderGuid, viewer, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void TheReachRow_DrawsOnlyWhatTheCardHolds()
    {
        _client.GetOrderContactAsync(TenantGuid, OrderGuid, Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(new HostClientContact(Guid.NewGuid(), null, null));

        var (cut, _) = RenderWithViewer();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cd-reach-btn")));
    }

    [Fact]
    public void ThePayerWithNoCard_GetsNoReachRow()
    {
        _client.GetOrderContactAsync(TenantGuid, OrderGuid, Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns((HostClientContact?)null);

        var (cut, _) = RenderWithViewer();

        cut.WaitForAssertion(() => _ = _client.Received(1).GetOrderContactAsync(TenantGuid, OrderGuid, Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()));
        Assert.Empty(cut.FindAll(".cd-reach"));
    }

    [Fact]
    public void WithNoViewer_NothingIsFetched_AndNoReachRowIsDrawn()
    {
        var cut = RenderDetail();

        Assert.Empty(cut.FindAll(".cd-reach"));
        _ = _client.DidNotReceiveWithAnyArgs().GetOrderContactAsync(default, default, default, default);
    }
}
