// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Modules.Platform.Domain.Places;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Components.Pages.Practitioner;

/// <summary>
/// The rows «Під назвою на сторінці» offers (#10444): what is marked, system rows only — the line never names an own condition (the domain refuses a key the space
/// does not have). One builder for the wizard's step 3 and the space's conditions editor (#12637).
/// </summary>
public static class PremisesUnderNameOptions
{
    public static IReadOnlyList<PremisesUnderNameSheet.UnderNameOption> Build(
        ICatalogueReader catalogue,
        IStringLocalizer<SharedResource> shared,
        IReadOnlyDictionary<string, int?> chosen,
        int? shelterMinutes,
        IReadOnlyDictionary<PlaceNearbyKind, int?> nearbyMetres)
    {
        var options = new List<PremisesUnderNameSheet.UnderNameOption>();
        var groups = catalogue.GetGroups(CatalogueKind.Amenity);
        foreach (var entry in catalogue.GetAll(CatalogueKind.Amenity).Where(e => chosen.ContainsKey(e.Key) || (e.Key == PlaceAmenity.ShelterKey && shelterMinutes is not null)))
        {
            var group = groups.FirstOrDefault(g => string.Equals(g.Key, entry.Group, StringComparison.OrdinalIgnoreCase));
            var label = Name(entry.NameUk, entry.NameEn);
            if (entry.Key == PlaceAmenity.ShelterKey)
            {
                if (shelterMinutes is > 0)
                    label = $"{label} · {shared["Wizard.Premises.UnderName.Minutes", shelterMinutes].Value}";
            }
            else if (entry.Detail == CatalogueDetailKind.Hours && chosen.TryGetValue(entry.Key, out var hours) && hours is { } h)
            {
                label = $"{label} · {shared["Wizard.Premises.UpToHours", h].Value}";
            }

            options.Add(new PremisesUnderNameSheet.UnderNameOption(entry.Key, label, group is null ? string.Empty : Name(group.NameUk, group.NameEn)));
        }

        foreach (var (kind, metres) in nearbyMetres)
        {
            var value = metres is { } m
                ? shared["Wizard.Premises.Nearby.Metres", m.ToString("N0", CultureInfo.CurrentUICulture)].Value
                : shared["Wizard.Premises.Nearby.Empty"].Value;
            options.Add(new PremisesUnderNameSheet.UnderNameOption(
                PlaceCharacteristics.NearbyKeyPrefix + kind, $"{shared["Wizard.Premises.Nearby.Metro"].Value} · {value}", shared["Wizard.Premises.Nearby"].Value));
        }

        return options;
    }

    public static string Name(string uk, string en) =>
        string.Equals(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, "uk", StringComparison.OrdinalIgnoreCase) ? uk : en;
}
