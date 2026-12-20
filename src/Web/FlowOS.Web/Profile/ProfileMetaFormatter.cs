// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Localization;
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

    /// <summary>The three-form rule lives in <see cref="UkrainianPlurals"/>, which the component library shares (#11831).</summary>
    public static string Plural(IStringLocalizer localizer, string keyPrefix, int n)
        => UkrainianPlurals.Plural(localizer, keyPrefix, n);

    public static string Plural(IStringLocalizer localizer, string keyPrefix, int n, params object[] extra)
        => UkrainianPlurals.Plural(localizer, keyPrefix, n, extra);
}
