// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Pages.Admin.Payments;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #10670 layer 2 — «Нова оплата» became the sheet «Посилання на оплату»; the old route stays only as a redirect to «Оплати».
public sealed class CheckoutRedirectTests : FlowOSTestContext
{
    [Fact]
    public void RetiredRoute_RedirectsToThePaymentsCell()
    {
        Render<CheckoutRedirectPage>();

        Assert.EndsWith("/me/feed?group=payments", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Fact]
    public void RetiredRoute_RendersNothingOfItsOwn()
    {
        var cut = Render<CheckoutRedirectPage>();

        Assert.True(string.IsNullOrWhiteSpace(cut.Markup));
    }
}
