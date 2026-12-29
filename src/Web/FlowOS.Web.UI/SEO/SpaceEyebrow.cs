// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.SEO;

/// <summary>The line above a space's name on its public pages: «Простір · Поділ, Київ», without a district «Простір · Київ» (D52-K28, owner 29.12).</summary>
internal static class SpaceEyebrow
{
    internal static IReadOnlyList<string> Of(IStringLocalizer<PublicResource> l, string? city, District? district)
    {
        var label = l["StudioHome.StudioLabel"].Value;
        return string.IsNullOrWhiteSpace(city) ? [label] : [label, PublicMetaDescriptions.CityWithDistrict(city, district)!];
    }
}
