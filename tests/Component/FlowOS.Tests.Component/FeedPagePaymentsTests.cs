using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Payments;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2326 — «Оплати»: pending-payment feed items render via the canon FlowCard (reusing PaymentFeedItem,
// already proven read-only in Admin/Payments/PaymentListPage) with the Accept sheet as their next-move;
// «Записати» (Record) is a group-level trigger, always visible even with zero pending payments.
public sealed class FeedPagePaymentsTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();
    private readonly BunitJSModuleInterop _feedFocus;

    public FeedPagePaymentsTests()
    {
        _feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        _feedFocus.SetupVoid("centreNow", _ => true);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed(
        PaymentsOnlyFeedStore store, FakePaymentClient paymentClient)
    {
        Services.AddScoped<IActiveFeedStore>(_ => store);
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());
        Services.AddScoped<IHostPaymentClient>(_ => paymentClient);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, TenantGuid.ToString()),
        ], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());
    }

    [Fact]
    public void PaymentsGroup_RendersPendingPayments_ViaFlowCard()
    {
        var store = new PaymentsOnlyFeedStore([Item("Vinyasa drop-in", 15000)]);
        var paymentClient = new FakePaymentClient();

        var cut = RenderFeed(store, paymentClient);

        cut.WaitForAssertion(() => Assert.Contains("Vinyasa drop-in", cut.Markup));
        Assert.NotEmpty(cut.FindAll(".fc-card"));
    }

    // #2440 — StudioName carries the payment status (an intentional slot reuse); the raw enum string
    // ("Pending") must not leak to the UI unlocalized.
    [Fact]
    public void PaymentsGroup_RendersLocalizedStatus_NotRawEnumString()
    {
        var store = new PaymentsOnlyFeedStore([Item("Vinyasa drop-in", 15000)]);
        var paymentClient = new FakePaymentClient();

        var cut = RenderFeed(store, paymentClient);

        cut.WaitForAssertion(() => Assert.Equal("Очікує", cut.Find(".fc-studio").TextContent.Trim()));
        Assert.DoesNotContain("Pending", cut.Markup);
    }

    [Fact]
    public void PaymentsGroup_RecordTrigger_StaysVisible_WhenNoPendingPayments()
    {
        var store = new PaymentsOnlyFeedStore([]);
        var paymentClient = new FakePaymentClient();

        var cut = RenderFeed(store, paymentClient);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd-pay-record")));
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
        cut.Find(".fc-open").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<PaymentDetail>()));

        var dock = Services.GetRequiredService<ShellDockState>();
        // The accept key is disabled until a method is chosen — the sheet body owns that input.
        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "check" && !k.Enabled);
        cut.Find(".pd-opt").Click();

        var acceptKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        Assert.True(acceptKey.Enabled);
        await cut.InvokeAsync(() => acceptKey.OnClick());

        cut.WaitForAssertion(() =>
        {
            Assert.True(paymentClient.AcceptCalled);
            Assert.Equal(TenantGuid, paymentClient.LastAcceptTenantId);
            Assert.Equal(item.Payment.Id, paymentClient.LastAcceptPaymentId);
            Assert.Empty(cut.FindComponents<PaymentDetail>()); // sheet closed
            Assert.Empty(cut.FindAll(".fd .fd-item"));         // accepted payment left the feed
        });
    }

    [Fact]
    public void ClickingRecordTrigger_OpensRecordSheet_AndConfirming_CallsRecordOfflineAsync()
    {
        var store = new PaymentsOnlyFeedStore([]);
        var paymentClient = new FakePaymentClient();

        var cut = RenderFeed(store, paymentClient);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fd-pay-record")));
        cut.Find(".fd-pay-record").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pay-sheet")));

        var inputs = cut.FindAll(".pay-input");
        inputs[1].Input("Cash for a drop-in"); // description
        inputs[2].Input("300"); // amount (UAH)
        cut.Find(".pay-opt").Click();
        cut.Find(".pay-confirm").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.True(paymentClient.RecordCalled);
            Assert.Equal(TenantGuid, paymentClient.LastRecordTenantId);
            Assert.Equal(30000, paymentClient.LastRecordAmountKopecks);
            Assert.Empty(cut.FindAll(".pay-sheet"));
        });
    }

    [Fact]
    public async Task DockAcceptKey_WhenAcceptFails_ShowsLocalizedErrorInTheSheet_ItemStays()
    {
        var item = Item("Vinyasa drop-in", 15000);
        var store = new PaymentsOnlyFeedStore([item]);
        var paymentClient = new FakePaymentClient(acceptException: new InvalidOperationException("payments.already_accepted"));

        var cut = RenderFeed(store, paymentClient);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fc-open")));
        cut.Find(".fc-open").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<PaymentDetail>()));
        cut.Find(".pd-opt").Click();

        var dock = Services.GetRequiredService<ShellDockState>();
        var acceptKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        await cut.InvokeAsync(() => acceptKey.OnClick());

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.Single(cut.FindComponents<PaymentDetail>()); // sheet stays open with the error
        Assert.Single(cut.FindAll(".fd .fd-item"));         // the payment is still pending
    }

    private static PaymentFeedItem Item(string description, long amountKopecks) => new(
        new FlowOS.Modules.Payments.Application.Queries.PaymentDto(
            Guid.NewGuid(), $"order-{Guid.NewGuid():N}", Guid.Empty, amountKopecks,
            description, "Pending", DateTimeOffset.UtcNow,
            null, null, null, "Daria Koval", null, null, null, null));

    private sealed class PaymentsOnlyFeedStore(IReadOnlyList<PaymentFeedItem> items) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([.. items]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public IReadOnlyList<FeedGroup> GetGroups(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles) =>
        [
            new FeedGroup(FeedGroupPolicy.PaymentsId, "Feed.GroupPayments", AllowsCreate: false, FeedRole.Payments,
                (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([.. items])),
        ];
    }

    private sealed class FakePaymentClient(Exception? acceptException = null) : IHostPaymentClient
    {
        public bool AcceptCalled { get; private set; }
        public Guid? LastAcceptTenantId { get; private set; }
        public Guid? LastAcceptPaymentId { get; private set; }
        public bool RecordCalled { get; private set; }
        public Guid? LastRecordTenantId { get; private set; }
        public long? LastRecordAmountKopecks { get; private set; }

        public Task<IReadOnlyList<HostPaymentView>> GetPendingAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HostPaymentView>>([]);

        public Task<HostPaymentView?> GetAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken)
            => Task.FromResult<HostPaymentView?>(null);

        public Task<Guid> RecordOfflineAsync(Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description, string method, string? clientDisplayName, CancellationToken cancellationToken)
        {
            RecordCalled = true;
            LastRecordTenantId = tenantId;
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

        public Task RefundAsync(Guid tenantId, Guid paymentId, string reason, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class NullFeedAssistProvider : IFeedAssistProvider
    {
        public FeedAssistSet? GetAssist(FeedRole role, string feedGroupId, FeedAssistContext context) => null;
    }

    private sealed class NullStudentClient : IStudentClient
    {
        public Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<StudentProfileDto?>(null);

        public Task<StudentProfileDto> SetDisciplinePreferencesAsync(
            PlatformActorId actorId, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<StudentProfileDto> SetLocationAsync(
            PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(
            PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudentFeedItemDto>>([]);
    }
}
