// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Memberships;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// Board MembershipExtendSheet (D52-M4): the term, the payment, and the two keys of the dock.
public sealed class MembershipExtendSheetTests : FlowOSTestContext
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset EndsOn = new(2099, 6, 10, 0, 0, 0, TimeSpan.Zero);

    private readonly IMembershipAdminClient _client = Substitute.For<IMembershipAdminClient>();
    private MembershipExtended? _extended;

    public MembershipExtendSheetTests() => Services.AddScoped(_ => _client);

    private IRenderedComponent<MembershipExtendSheet> Render(bool canTakePayment = true, long? price = 160_000, bool unlimited = false) =>
        Render<MembershipExtendSheet>(p => p
            .Add(c => c.Membership, new TenantMembershipView(
                Guid.NewGuid(), Guid.NewGuid(), "Тетяна Гнатюк", "8 занять", "Active", 1, EndsOn.AddDays(-60), EndsOn, IsUnlimited: unlimited, IsExpiring: true))
            .Add(c => c.TenantId, Tenant)
            .Add(c => c.SalePriceKopecks, price)
            .Add(c => c.CanTakePayment, canTakePayment)
            .Add(c => c.OnExtended, EventCallback.Factory.Create<MembershipExtended>(this, e => _extended = e)));

    private DockKey Key(string label) => Services.GetRequiredService<ShellDockState>().Current!.Keys!.Single(k => k.Label == label);

    [Fact]
    public void Opens_OnPlusThirtyDays_FromTheCurrentEnd_AndSaysTheResultInWords()
    {
        var cut = Render();

        Assert.Equal("true", cut.FindAll(".mxs-opt")[0].GetAttribute("aria-checked"));
        Assert.Contains("10", cut.Find(".mxs-v").TextContent);
        Assert.Contains("2099", cut.Find(".mxs-result b").TextContent);
        Assert.Contains("10 July 2099", cut.Find(".mxs-result b").TextContent);
    }

    [Fact]
    public void ThreeMonths_CountsFromTheSameEnd()
    {
        var cut = Render();

        cut.FindAll(".mxs-opt")[1].Click();

        Assert.Contains("10 September 2099", cut.Find(".mxs-result b").TextContent);
    }

    [Fact]
    public void PaymentIsOnByDefault_WithTheSalePrice_AndAbsentWithoutAnOnlineRail()
    {
        var on = Render();
        Assert.Equal("true", on.Find(".mxs-switch").GetAttribute("aria-checked"));
        Assert.Equal("1600", on.Find(".mxs-amount").GetAttribute("value"));

        var none = Render(canTakePayment: false);
        Assert.Empty(none.FindAll(".mxs-switch"));
    }

    [Fact]
    public async Task Confirm_ExtendsTo_TheNewEnd_AndReportsTheSum_WhenPaymentIsOn()
    {
        var cut = Render();

        await cut.InvokeAsync(() => Key("Extend").OnClick.InvokeAsync());

        await _client.Received(1).ExtendMembershipAsync(Tenant, Arg.Any<Guid>(), new DateTimeOffset(2099, 7, 10, 0, 0, 0, TimeSpan.Zero), Arg.Any<CancellationToken>());
        Assert.Equal(1600m, _extended!.AmountUah);
        Assert.Equal(new DateOnly(2099, 7, 10), _extended.NewEnd);
    }

    [Fact]
    public async Task Confirm_ReportsNoSum_WhenThePaymentSwitchIsOff()
    {
        var cut = Render();
        cut.Find(".mxs-switch").Click();

        await cut.InvokeAsync(() => Key("Extend").OnClick.InvokeAsync());

        Assert.Null(_extended!.AmountUah);
    }

    [Fact]
    public void WithPaymentOn_AndNoSum_TheConfirmKeyWaits()
    {
        Render(price: null);

        Assert.False(Key("Extend").Enabled);
    }

    [Fact]
    public async Task ARefusedExtension_SaysSo_AndKeepsTheSheet()
    {
        _client.ExtendMembershipAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns<Task<FlowOS.Modules.Memberships.Application.Queries.MembershipDto>>(_ => throw new InvalidOperationException("membership.extension_not_later"));
        var cut = Render();

        await cut.InvokeAsync(() => Key("Extend").OnClick.InvokeAsync());

        Assert.Null(_extended);
        Assert.NotEmpty(cut.Find(".mxs-error").TextContent);
    }
}
