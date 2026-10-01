// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using Bunit;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Shop;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #6742 — the four FlowEntityPicker wrappers passed English string literals for their loading / empty
// text, so a Ukrainian-speaking admin saw English. Asserted under `uk` on purpose: under `en` a literal and
// a correct lookup render the same words, so an en-only test passes on the broken code.
public sealed class EntityPickerWrapperLocalizationTests : FlowOSTestContext
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());

    public EntityPickerWrapperLocalizationTests()
    {
        var schedule = Substitute.For<IScheduleAdminClient>();
        schedule.GetSlotsAsync(Arg.Any<TenantId>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(new PagedResult<ScheduleSlotDto>([], 0, 1, 50));
        Services.AddSingleton(schedule);

        var shop = Substitute.For<IShopAdminClient>();
        shop.GetProductsAsync(Arg.Any<TenantId>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(new PagedResult<ProductDto>([], 0, 1, 50));
        Services.AddSingleton(shop);

        Services.AddSingleton<IClassCheckoutClient>(new NullClassCheckoutClient());
        Services.AddSingleton<IShopOrderCheckoutClient>(new NullShopOrderCheckoutClient());
    }

    [Fact]
    public void FlowSlotPicker_EmptyMessage_IsLocalized() => InUk(() =>
    {
        var cut = Render<FlowSlotPicker>(p => p.Add(x => x.TenantId, Tenant));
        cut.WaitForAssertion(() => Assert.Contains(Shared("Picker.SlotsEmpty"), cut.Markup, StringComparison.Ordinal));
        Assert.Contains("Подія", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("No upcoming", cut.Markup, StringComparison.Ordinal);
    });

    [Fact]
    public void FlowProductPicker_HelpAndEmptyMessage_AreLocalized() => InUk(() =>
    {
        var cut = Render<FlowProductPicker>(p => p.Add(x => x.TenantId, Tenant));
        cut.WaitForAssertion(() => Assert.Contains(Shared("Picker.ProductsEmpty"), cut.Markup, StringComparison.Ordinal));
        Assert.Contains(Shared("Picker.ProductHelp"), cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Available catalog", cut.Markup, StringComparison.Ordinal);
    });

    [Fact]
    public void FlowClassCheckoutPicker_EmptyText_IsLocalized() => InUk(() =>
    {
        var cut = Render<FlowClassCheckoutPicker>(p => p.Add(x => x.TenantId, Tenant));
        cut.WaitForAssertion(() => Assert.Contains(Shared("Picker.ClassesEmpty"), cut.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("No classes", cut.Markup, StringComparison.Ordinal);
    });

    [Fact]
    public void FlowShopOrderCheckoutPicker_EmptyText_IsLocalized() => InUk(() =>
    {
        var cut = Render<FlowShopOrderCheckoutPicker>(p => p
            .Add(x => x.TenantId, Tenant)
            .Add(x => x.ClientId, Guid.NewGuid()));
        cut.WaitForAssertion(() => Assert.Contains(Shared("Picker.OrdersEmpty"), cut.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("No unsettled", cut.Markup, StringComparison.Ordinal);
    });

    [Fact]
    public void TheUkrainianValues_AreNotTheEnglishOnes() => InUk(() =>
    {
        foreach (var key in new[] { "Picker.SlotsLoading", "Picker.SlotsEmpty", "Picker.ProductsLoading", "Picker.ProductsEmpty",
                     "Picker.ClassesLoading", "Picker.ClassesEmpty", "Picker.OrdersLoading", "Picker.OrdersEmpty" })
        {
            Assert.NotEqual(EnglishOf(key), Shared(key));
        }
    });

    private string Shared(string key)
        => Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.SharedResource>>()[key].Value;

    private string EnglishOf(string key)
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("en");
            return Shared(key);
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    private static void InUk(Action body)
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("uk");
            body();
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }
}
