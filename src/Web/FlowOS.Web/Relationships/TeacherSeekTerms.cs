// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Relationships;

// «ср, сб · вечір» (D52-X63c, boards LeadersSeek / SpaceSeekTeacherSheet): the days and the part of the day of a request for a teacher, in words — the one reading the host's block and the teacher's sheet share.
internal static class TeacherSeekTerms
{
    public static string When(SeekWhen when, IStringLocalizer<FlowOS.Web.Localization.PublicResource> localizer)
    {
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        var days = string.Join(", ", SeekFormState.Week.Where(d => when.Days.HasFlag(d)).Select(d => localizer[$"Seek.Day.{d}"].Value.ToLower(culture)));
        var parts = string.Join(", ", SeekFormState.DayParts.Where(p => when.Parts.HasFlag(p)).Select(p => localizer[$"Seek.Part.{p}"].Value.ToLower(culture)));
        return string.Join(" · ", new[] { days, parts }.Where(p => p.Length > 0));
    }
}
