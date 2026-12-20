// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Localization;

public static class UkrainianPlurals
{
    /// <summary>
    /// Looks up `{keyPrefix}.One/.Few/.Many` for the current UI culture and formats it with <paramref name="n"/>.
    /// Public so any surface with its own Ukrainian count-noun phrase (not just the profile hero's) reuses the
    /// one Slavic three-form rule instead of adding a second copy that can drift out of sync (e.g. the trust
    /// ledger's act count and act-history label, #4498).
    /// </summary>
    public static string Plural(IStringLocalizer localizer, string keyPrefix, int n)
        => Plural(localizer, keyPrefix, n, []);

    /// <summary>
    /// Same three-form lookup, for a template that needs more than the count itself (e.g. "{0} contacts
    /// since {1}", #4577) — <paramref name="n"/> is always format argument 0, <paramref name="extra"/>
    /// fills 1.. onward. Kept as an overload rather than a second helper so a caller with a compound
    /// template still shares the one Slavic form-selection rule.
    /// </summary>
    public static string Plural(IStringLocalizer localizer, string keyPrefix, int n, params object[] extra)
    {
        var form = UkrainianForm(n);
        var template = localizer[$"{keyPrefix}.{form}"].Value;
        var args = new object[extra.Length + 1];
        args[0] = n;
        extra.CopyTo(args, 1);
        return string.Format(CultureInfo.CurrentCulture, template, args);
    }

    // Picks one/few/many for the current UI culture. Ukrainian uses the Slavic 3-form rule;
    // other cultures collapse to one/other (few == many in their resources).
    private static string UkrainianForm(int n)
    {
        if (!CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("uk", StringComparison.OrdinalIgnoreCase))
            return n == 1 ? "One" : "Many";

        var mod10 = n % 10;
        var mod100 = n % 100;
        if (mod10 == 1 && mod100 != 11) return "One";
        if (mod10 >= 2 && mod10 <= 4 && (mod100 < 12 || mod100 > 14)) return "Few";
        return "Many";
    }
}
