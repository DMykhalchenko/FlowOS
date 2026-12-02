// SPDX-License-Identifier: Apache-2.0
using System.Globalization;

namespace FlowOS.Web.Presentation;

/// <summary>What the A5 poster (D52-X54, DEC-340 item 4; board PosterSheet) prints about a space: nothing on it goes stale, so no schedule and no prices.</summary>
/// <param name="Name">The space's name.</param>
/// <param name="LogoRef">The opaque media ref of its logo (served at <c>/media/{ref}</c>); null draws the initials.</param>
/// <param name="Slug">The public slug the QR and the short link lead to.</param>
/// <param name="Line">«Хатха · Віньяса · Пілатес · Поділ, Київ», or null when the space has neither directions nor a place.</param>
public sealed record PosterSheetModel(string Name, string? LogoRef, string Slug, string? Line);

/// <summary>The text rules of the poster sheet, kept pure so each one is tested on its own.</summary>
public static class PosterSheetText
{
    // The board draws three directions in one line above the rule; a fourth would wrap it and push the QR down.
    public const int MaxDirections = 3;

    // Board PosterSheetLongName: a name that no longer fits one 30 px line of the 440 px column is set at 24 px, two lines at most, then «…».
    public const int LongNameFrom = 29;

    private static readonly CultureInfo Uk = CultureInfo.GetCultureInfo("uk-UA");

    /// <summary>«ПД» for «Простір Дихання»: the first letter of each of the first two words; one word gives one letter.</summary>
    public static string Initials(string name)
    {
        var letters = name
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(word => word.FirstOrDefault(char.IsLetterOrDigit))
            .Where(c => c != default)
            .Take(2)
            .ToArray();
        return new string(letters).ToUpper(Uk);
    }

    public static bool IsLongName(string name) => name.Trim().Length >= LongNameFrom;

    /// <summary>The directions (at most <see cref="MaxDirections"/>, in the order given, without repeats), then the place, joined by « · ».</summary>
    public static string? Line(IEnumerable<string> directions, string? place)
    {
        var parts = directions
            .Where(d => !string.IsNullOrWhiteSpace(d))
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .Take(MaxDirections)
            .ToList();
        if (!string.IsNullOrWhiteSpace(place))
            parts.Add(place);
        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    /// <summary>«flowos.in.ua/s/dykhannia»: the address a person types when the camera does not read the code, without the scheme and the marks.</summary>
    public static string ShortLink(string origin, string slug)
    {
        var host = Uri.TryCreate(origin, UriKind.Absolute, out var uri) ? uri.Authority : origin.TrimEnd('/');
        return $"{host}/s/{slug}";
    }
}
