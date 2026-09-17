// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Profile;

public enum ProfileRole
{
    Practitioner,
    Host,
    Student,
}

// Builds the Profile hero meta lines (page-canon §5a) from the raw ProfileHeroDto numbers,
// applying Ukrainian 3-form pluralisation. Practitioner/Host carry one line
// (location · practice-time · classes conducted); a student carries location · practice-time on the
// first line and «відвідано N занять» on the second (classes attended).
public static class ProfileMetaFormatter
{
    public static (IReadOnlyList<string> Primary, string? Secondary) Build(
        ProfileHeroDto hero, ProfileRole role, IStringLocalizer localizer)
    {
        var primary = new List<string>(3);

        if (!string.IsNullOrWhiteSpace(hero.Location))
            primary.Add(hero.Location!);

        // #5845 — PracticeYears is the owner-declared years practising their DISCIPLINE (PractitionerDetail
        // spec §"One source, not two"), a fact about the person, not about how long they have run a
        // studio. A Host branch here once relabelled the same number "хостить N років" ("hosting N
        // years") — true before #2818 replaced its source with the craft-practice figure, false since:
        // a teacher of twenty years who opened their studio last month showed "hosting 20 years". There
        // is no host-tenure figure to show instead, so every role reads the one honest label.
        if (hero.ShowPracticeTime && hero.PracticeYears is int years && years >= 1)
            primary.Add(Plural(localizer, "ProfileSocial.PracticeYears", years));

        // Practitioner & host: classes conducted on the primary line. Student: classes attended on a
        // second line (a different verb, «відвідано»).
        if (role == ProfileRole.Student)
        {
            var secondary = Plural(localizer, "ProfileSocial.Attended", hero.ClassCount);
            return (primary, secondary);
        }

        primary.Add(Plural(localizer, "ProfileSocial.Classes", hero.ClassCount));
        return (primary, null);
    }

    /// <summary>
    /// «N занять» in the correct Ukrainian form.
    /// </summary>
    /// <remarks>
    /// Public so surfaces outside the profile hero state the same tally the same way — Discover's
    /// PractitionerDetail shows a conducted-class count too (#2818). Exposing this instead of letting
    /// the second surface add its own resource keys keeps ONE Slavic three-form rule and one set of
    /// strings: two copies of a plural rule drift the moment either is translated again.
    /// </remarks>
    public static string ClassCount(IStringLocalizer localizer, int n)
        => Plural(localizer, "ProfileSocial.Classes", n);

    /// <summary>
    /// «N років практики» in the correct Ukrainian form — the SAME string the unified Profile hero uses
    /// for its practice-time, reused on Discover's PractitionerDetail so the owner-declared experience
    /// (#2818) reads identically to the derived one and no second set of plural strings can drift.
    /// </summary>
    public static string YearsOfPractice(IStringLocalizer localizer, int years)
        => Plural(localizer, "ProfileSocial.PracticeYears", years);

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
