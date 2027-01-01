// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Shop;

internal static class ShopStock
{
    private const int LowFrom = 5;

    internal static string Text(IStringLocalizer<PublicResource> localizer, int stock) => stock switch
    {
        <= 0 => localizer["StudioShop.OutOfStock"],
        <= LowFrom => string.Format(CultureInfo.CurrentCulture, localizer["StudioShop.Left"].Value, stock),
        _ => localizer["StudioShop.InStock"],
    };
}
