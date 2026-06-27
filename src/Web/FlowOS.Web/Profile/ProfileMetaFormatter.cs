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

        if (hero.ShowPracticeTime && hero.PracticeYears is int years && years >= 1)
        {
            var key = role == ProfileRole.Host ? "ProfileSocial.HostYears" : "ProfileSocial.PracticeYears";
            primary.Add(Plural(localizer, key, years));
        }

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

    private static string Plural(IStringLocalizer localizer, string keyPrefix, int n)
    {
        var form = UkrainianForm(n);
        var template = localizer[$"{keyPrefix}.{form}"].Value;
        return string.Format(CultureInfo.CurrentCulture, template, n);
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
