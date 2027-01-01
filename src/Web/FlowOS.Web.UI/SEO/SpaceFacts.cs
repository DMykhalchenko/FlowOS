// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Web.Localization;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.SEO;

/// <summary>What the front door of a space says about it in words: the title and the description of the document, and the one sentence under the name (D52-V1).</summary>
public static class SpaceFacts
{
    private const int WeekDays = 7;

    // #10315 — the title names what is taught and where; the disciplines are the space's own (StudioBusinessFacts), shown by their display names.
    public static string Title(IStringLocalizer<PublicResource> words, StudioPublicHome home, IReadOnlyList<DisciplineTaxonomyEntry> taxonomy) =>
        PublicMetaDescriptions.StudioTitle(words, home.Name, home.Business?.District, home.AddressLocality, Disciplines(home, taxonomy));

    public static string Description(IStringLocalizer<PublicResource> words, StudioPublicHome home, IReadOnlyList<DisciplineTaxonomyEntry> taxonomy, DateTimeOffset now)
    {
        var (count, minPrice) = Week(home, now);
        return PublicMetaDescriptions.StudioHome(
            words, CultureInfo.CurrentUICulture, home.Name, home.StreetAddress, PublicMetaDescriptions.CityWithDistrict(home.AddressLocality, home.Business?.District), count, minPrice, home.Trial, Disciplines(home, taxonomy));
    }

    // #10025 — who / where / how many this week / how much; the same words, behind the name, are the description.
    public static string? Sentence(IStringLocalizer<PublicResource> words, StudioPublicHome home, IReadOnlyList<DisciplineTaxonomyEntry> taxonomy, DateTimeOffset now)
    {
        var (count, minPrice) = Week(home, now);
        return PublicMetaDescriptions.StudioFacts(
            words, CultureInfo.CurrentUICulture, home.StreetAddress, PublicMetaDescriptions.CityWithDistrict(home.AddressLocality, home.Business?.District), count, minPrice, home.Trial, Disciplines(home, taxonomy));
    }

    private static IEnumerable<string> Disciplines(StudioPublicHome home, IReadOnlyList<DisciplineTaxonomyEntry> taxonomy) =>
        (home.Business?.Disciplines ?? []).Select(d => DisciplineDisplayName.Resolve(d, taxonomy));

    private static (int Count, long? MinPriceKopecks) Week(StudioPublicHome home, DateTimeOffset now)
    {
        var week = home.UpcomingSlots.Where(s => s.StartUtc < now.AddDays(WeekDays)).ToList();
        return (week.Count, week.Where(s => s.PriceKopecks is > 0).Select(s => s.PriceKopecks).DefaultIfEmpty().Min());
    }
}
