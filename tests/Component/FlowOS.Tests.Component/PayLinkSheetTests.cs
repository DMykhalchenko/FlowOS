// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Web.CRM;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Payments;
using FlowOS.Web.Shop;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #10670 (boards PayLinkClass / PayLinkFree / PayLinkQr) — the sheet «Посилання на оплату»: three tabs, a class chosen from a LIST of rows (nearest first, the rest under «Інші заняття ›»), «Кому», «Сума» from the price,
// «Створити» → the QR and «Чекаємо оплату…».
public sealed class PayLinkSheetTests : FlowOSTestContext
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 11, 17, 12, 0, 0, TimeSpan.Zero);

    private readonly IPayLinkClient _links = Substitute.For<IPayLinkClient>();
    private readonly IClassCheckoutClient _classes = Substitute.For<IClassCheckoutClient>();
    private readonly IShopAdminClient _shop = Substitute.For<IShopAdminClient>();
    private readonly ICrmAdminClient _crm = Substitute.For<ICrmAdminClient>();
    private readonly Guid _clientId = Guid.NewGuid();

    public PayLinkSheetTests()
    {
        Services.AddSingleton(_links);
        Services.AddSingleton(_classes);
        Services.AddSingleton(_shop);
        Services.AddSingleton(_crm);
        Services.AddSingleton(Substitute.For<IPaymentAdminClient>());
        Services.AddSingleton<TimeProvider>(new FixedTime(Now));
        _crm.GetClientAsync(Tenant, _clientId, Arg.Any<CancellationToken>()).Returns(new ClientDto(_clientId, "Ірина", "Шевчук", null, null, "Active", true, false));
        _classes.GetAttendeesAsync(Tenant, Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns([]);
        _shop.GetAllProductsAsync(Tenant, Arg.Any<CancellationToken>()).Returns([]);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static CheckoutableOccurrenceDto Occ(string title, int hoursFromNow, long? price = 35000) =>
        new(Guid.NewGuid(), title, Now.AddHours(hoursFromNow), Now.AddHours(hoursFromNow + 1), 12, "Олена К.", "Світлий зал", price);

    private IRenderedComponent<PayLinkSheet> RenderSheet(Guid? clientId = null, params CheckoutableOccurrenceDto[] classes)
    {
        _classes.GetOccurrencesAsync(Tenant, Arg.Any<CancellationToken>()).Returns(classes);
        return Render<PayLinkSheet>(p => p.Add(c => c.Tenant, Tenant).Add(c => c.ClientId, clientId).Add(c => c.ActorId, Guid.NewGuid()).Add(c => c.OnClose, () => { }));
    }

    [Fact]
    public void TheSheet_HasThreeTabs_AndTheClassesAreRows_NotATable()
    {
        var cut = RenderSheet(null, Occ("Хатха", 2), Occ("Інтенсив", 26));

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=pay-link-class]").Count));
        Assert.Equal(3, cut.FindAll("[role=tab]").Count);
        Assert.Empty(cut.FindAll("table"));
    }

    [Fact]
    public void TheNearestClassesComeFirst_AndThePastOnesWaitBehindOtherClasses()
    {
        var cut = RenderSheet(null, Occ("Минуле-1", -30), Occ("Минуле-2", -50), Occ("Завтра", 24), Occ("Сьогодні", 2), Occ("Післязавтра", 48), Occ("Далеке", 72));

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("[data-testid=pay-link-class]").Count));
        var titles = cut.FindAll("[data-testid=pay-link-class] .plk-row-title").Select(t => t.TextContent.Trim()).ToArray();
        Assert.Equal(["Сьогодні", "Завтра", "Післязавтра"], titles);

        cut.Find("[data-testid=pay-link-more]").Click();

        Assert.Equal(6, cut.FindAll("[data-testid=pay-link-class]").Count);
        Assert.Empty(cut.FindAll("[data-testid=pay-link-more]"));
    }

    [Fact]
    public void PickingAClass_FillsTheAmountFromItsPrice_AndTheKeyWaitsForWhoPays()
    {
        var cut = RenderSheet(null, Occ("Хатха", 2, 35000));
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=pay-link-class]")));

        cut.Find("[data-testid=pay-link-class]").Click();

        Assert.Contains("350", cut.FindAll("input").Last().GetAttribute("value"));
        Assert.True(cut.FindAll("button.plk-key").Single(b => b.GetAttribute("aria-label") == "Create").HasAttribute("disabled"));
    }

    // #12056 — a discounted first class: the booking's order owes 300 of a 500 class, and the sum is that, not the price.
    [Fact]
    public void FromAStudentsCard_PickingAClassTheirBookingOwesLessFor_FillsWhatIsOwed()
    {
        var occ = Occ("Хатха", 2, 50000);
        _links.GetOwedForClassAsync(Tenant, Arg.Any<FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId>(), _clientId, occ.SlotId, Arg.Any<CancellationToken>()).Returns(30000L);
        var cut = RenderSheet(_clientId, occ);
        cut.WaitForAssertion(() => Assert.Contains("Ірина Шевчук", cut.Find("[data-testid=pay-link-whom]").TextContent));

        cut.Find("[data-testid=pay-link-class]").Click();

        cut.WaitForAssertion(() => Assert.Contains("300", cut.FindAll("input").Last().GetAttribute("value")));
    }

    // #12056 — the class first, then the person: the sum follows the person picked, and goes back to the price for one whose booking owes nothing yet.
    [Fact]
    public async Task PickingThePersonAfterTheClass_FillsWhatTheirBookingOwes_AndAnotherPersonGetsThePriceBack()
    {
        var occ = Occ("Хатха", 2, 50000);
        var other = new ClientDto(Guid.NewGuid(), "Олег", "Бондар", null, null, "Active", true, false);
        _links.GetOwedForClassAsync(Tenant, Arg.Any<FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId>(), _clientId, occ.SlotId, Arg.Any<CancellationToken>()).Returns(30000L);
        var cut = RenderSheet(null, occ);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=pay-link-class]")));
        cut.Find("[data-testid=pay-link-class]").Click();
        Assert.Contains("500", cut.FindAll("input").Last().GetAttribute("value"));

        cut.Find("[data-testid=pay-link-whom]").Click();
        var picker = cut.FindComponent<FlowClientPicker>();
        await cut.InvokeAsync(() => picker.Instance.SelectedChanged.InvokeAsync(new ClientDto(_clientId, "Ірина", "Шевчук", null, null, "Active", true, false)));

        cut.WaitForAssertion(() => Assert.Contains("300", cut.FindAll("input").Last().GetAttribute("value")));

        cut.Find("[data-testid=pay-link-whom]").Click();
        picker = cut.FindComponent<FlowClientPicker>();
        await cut.InvokeAsync(() => picker.Instance.SelectedChanged.InvokeAsync(other));

        cut.WaitForAssertion(() => Assert.Contains("500", cut.FindAll("input").Last().GetAttribute("value")));
    }

    [Fact]
    public void FromAStudentsCard_WhoPaysIsAlreadyChosen_AndTheKeyIsLive()
    {
        var cut = RenderSheet(_clientId, Occ("Хатха", 2, 35000));
        cut.WaitForAssertion(() => Assert.Contains("Ірина Шевчук", cut.Find("[data-testid=pay-link-whom]").TextContent));

        cut.Find("[data-testid=pay-link-class]").Click();

        Assert.False(cut.FindAll("button.plk-key").Single(b => b.GetAttribute("aria-label") == "Create").HasAttribute("disabled"));
    }

    [Fact]
    public void Create_ShowsTheQr_TheSum_AndWaitsForThePayment()
    {
        var occ = Occ("Хатха", 2, 35000);
        var checkout = new OnlineCheckoutResult(PaymentProvider.Monobank, Guid.NewGuid(), null, null, "https://pay.example/abc");
        _links.CreateForClassAsync(Tenant, Arg.Any<FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId>(), _clientId, occ, 35000, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(PayLinkResult.Linked(checkout));
        var cut = RenderSheet(_clientId, occ);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=pay-link-class]")));
        cut.Find("[data-testid=pay-link-class]").Click();

        cut.FindAll("button.plk-key").Single(b => b.GetAttribute("aria-label") == "Create").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=pay-link-qr]")));
        Assert.Contains("350", cut.Find(".plk-sum").TextContent);
        Assert.Contains("Waiting for the payment", cut.Markup);
        Assert.Single(cut.FindAll("[data-testid=pay-link-share]"));
    }

    // #11287 — share.js answers a STRING ('shared' / 'copied' / 'failed' / 'unsupported' / 'cancelled'); reading it as a bool is a JsonException, which the sheet's JS filter does not catch, so a press that worked dropped the circuit.
    [Theory]
    [InlineData("shared")]
    [InlineData("copied")]
    [InlineData("cancelled")]
    [InlineData("failed")]
    [InlineData("unsupported")]
    public void TheShareKey_ReadsTheStringResultOfTheShareModule_AndTheSheetStaysOpen(string result)
    {
        var shareModule = JSInterop.SetupModule($"./js/share.js?v={FlowOS.Web.AssetVersion.Current}");
        shareModule.Setup<string>("shareOrCopy", _ => true).SetResult(result);
        var occ = Occ("Хатха", 2, 35000);
        var checkout = new OnlineCheckoutResult(PaymentProvider.Monobank, Guid.NewGuid(), null, null, "https://pay.example/abc");
        _links.CreateForClassAsync(Tenant, Arg.Any<FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId>(), _clientId, occ, 35000, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(PayLinkResult.Linked(checkout));
        var cut = RenderSheet(_clientId, occ);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=pay-link-class]")));
        cut.Find("[data-testid=pay-link-class]").Click();
        cut.FindAll("button.plk-key").Single(b => b.GetAttribute("aria-label") == "Create").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=pay-link-share]")));

        cut.Find("[data-testid=pay-link-share]").Click();

        cut.WaitForAssertion(() => shareModule.VerifyInvoke("shareOrCopy"));
        Assert.Single(cut.FindAll("[data-testid=pay-link-qr]"));
    }

    [Fact]
    public void ARefusal_IsSaidInWords_AndNoQrIsShown()
    {
        var occ = Occ("Хатха", 2, 35000);
        _links.CreateForClassAsync(Tenant, Arg.Any<FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId>(), _clientId, occ, 35000, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(PayLinkResult.Refused("act.occurrence_already_sealed"));
        var cut = RenderSheet(_clientId, occ);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=pay-link-class]")));
        cut.Find("[data-testid=pay-link-class]").Click();

        cut.FindAll("button.plk-key").Single(b => b.GetAttribute("aria-label") == "Create").Click();

        cut.WaitForAssertion(() => Assert.Contains("already ended", cut.Find("[data-testid=pay-link-error]").TextContent));
        Assert.Empty(cut.FindAll("[data-testid=pay-link-qr]"));
    }

    [Fact]
    public void ANoLinkTab_NeedsWhatFor_BeforeTheKeyIsLive()
    {
        var cut = RenderSheet(_clientId);
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("[role=tab]").Count));

        cut.Find("[data-testid=pay-link-tab-Free]").Click();
        var key = () => cut.FindAll("button.plk-key").Single(b => b.GetAttribute("aria-label") == "Create");

        Assert.True(key().HasAttribute("disabled"));
    }
}
