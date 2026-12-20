// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Places;

namespace FlowOS.Web.SEO;

/// <summary>
/// One thing a space STATED about its premises, as <c>LocationFeatureSpecification</c> says it (DEC-413 item 4): backup power, the shelter (with the minutes the space states), showers, mats and props, step-free access.
/// Only a system amenity the owner ticked — an own free-text entry is never read into markup, and nothing is inferred from what is absent.
/// </summary>
/// <param name="Name">The catalogue's name of the amenity in the viewer's language.</param>
/// <param name="Detail">The distance or the hours the space gave, written as the page writes it; null when it gave none.</param>
public sealed record AmenityFeatureFact(string Name, string? Detail = null)
{
    private const string Generator = "power.generator";
    private const string Shelter = "safety.shelter";
    private const string Shower = "comfort.shower";
    private const string StepFree = "access.step_free";
    private const string PropsPrefix = "props.";

    internal static bool IsNamedInMarkup(string key) =>
        key is Generator or Shelter or Shower or StepFree || key.StartsWith(PropsPrefix, StringComparison.Ordinal);

    public static IReadOnlyList<AmenityFeatureFact> From(PlaceConditionsDto conditions)
    {
        var uk = string.Equals(System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, "uk", StringComparison.OrdinalIgnoreCase);
        return [.. conditions.Groups
            .SelectMany(g => g.Items)
            .Where(i => !i.IsOwn && IsNamedInMarkup(i.Key))
            .Select(i => new AmenityFeatureFact(i.Name, DetailOf(i, uk)))];
    }

    // «Генератор · до 6 год» and the shelter's minutes are the owner's numbers; the words around them are the page's.
    private static string? DetailOf(PlaceConditionItemDto item, bool uk) => item.Key switch
    {
        Generator when item.Hours is { } hours => uk ? $"до {hours} год" : $"up to {hours} h",
        Shelter when item.ShelterMinutes is { } minutes => uk ? $"{minutes} хв" : $"{minutes} min",
        _ => null,
    };
}
