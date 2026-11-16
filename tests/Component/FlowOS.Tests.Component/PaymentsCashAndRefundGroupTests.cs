using Bunit;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Components.Shared.Settings;
using Microsoft.Extensions.DependencyInjection;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-260 D23-K7 / K8 — boards PayProviders, PayProvidersCashOff, PayRefundWay, PayRefundWayCashOff.
public sealed class PaymentsCashAndRefundGroupTests : FlowOSTestContext
{
    private string T(string key) => Services.GetRequiredService<IStringLocalizer<SharedResource>>()[key].Value;

    private IRenderedComponent<PaymentsCashAndRefundGroup> Render(TenantPaymentSettings settings)
    {
        Services.GetRequiredService<FakeTenantPaymentSettingsClient>().Current = settings;
        return Render<PaymentsCashAndRefundGroup>(p => p.Add(c => c.TenantId, Guid.NewGuid()));
    }

    [Fact]
    public void Defaults_CashIsOn_AndRefundsGoTheSameWay_WithNoOffNote()
    {
        var cut = Render(TenantPaymentSettings.Default);

        Assert.Equal("true", cut.Find("[data-testid=cash-accepted-switch]").GetAttribute("aria-checked"));
        Assert.Contains(T("PaymentsSettings.RefundSameWayShort"), cut.Find("[data-testid=refund-way-row]").TextContent);
        Assert.DoesNotContain(T("PaymentsSettings.CashOffSub"), cut.Markup);
    }

    [Fact]
    public async Task SwitchingCashOff_IsSavedAtOnce_AndSaysSoUnderTheRow()
    {
        var cut = Render(TenantPaymentSettings.Default);

        await cut.Find("[data-testid=cash-accepted-switch]").ClickAsync(new());

        Assert.False(Services.GetRequiredService<FakeTenantPaymentSettingsClient>().Current.CashAccepted);
        Assert.Equal("false", cut.Find("[data-testid=cash-accepted-switch]").GetAttribute("aria-checked"));
        Assert.Contains(T("PaymentsSettings.CashOffSub"), cut.Markup);
    }

    [Fact]
    public async Task ChoosingCash_InTheSheet_IsSavedAtOnce_AndTheRowReadsIt()
    {
        var cut = Render(TenantPaymentSettings.Default);

        await cut.Find("[data-testid=refund-way-row]").ClickAsync(new());
        await cut.Find("[data-testid=refund-way-cash]").ClickAsync(new());

        Assert.Equal(RefundDestination.Cash, Services.GetRequiredService<FakeTenantPaymentSettingsClient>().Current.RefundDestination);
        Assert.Empty(cut.FindAll("[data-testid=refund-way-cash]"));
        Assert.Contains(T("PaymentsSettings.RefundCash"), cut.Find("[data-testid=refund-way-row]").TextContent);
    }

    [Fact]
    public async Task WithCashOff_TheCashWayIsDisabledInTheSheet_AndCannotBeChosen()
    {
        var cut = Render(new TenantPaymentSettings(false, RefundDestination.SameWay));

        await cut.Find("[data-testid=refund-way-row]").ClickAsync(new());
        var cash = cut.Find("[data-testid=refund-way-cash]");
        await cash.ClickAsync(new());

        Assert.Equal("true", cash.GetAttribute("aria-disabled"));
        Assert.Contains(T("PaymentsSettings.RefundCashOffSub"), cash.TextContent);
        Assert.Equal(RefundDestination.SameWay, Services.GetRequiredService<FakeTenantPaymentSettingsClient>().Current.RefundDestination);
    }
}
