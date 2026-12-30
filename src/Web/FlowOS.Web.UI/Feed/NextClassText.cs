// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Relationships;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Feed;

/// <summary>The words about an offered class (D52-X108), one for «Актуальне» on both hosts and «Зараховано». The date follows the language of the words around it.</summary>
internal static class NextClassText
{
    public static string Time(NextClass next, StudioTime studioTime) => studioTime.ToDisplay(next.StartUtc).ToString("HH:mm", CultureInfo.CurrentUICulture);

    /// «ср, 14 жовтня · Марія Б.»
    public static string DateAndLeader(NextClass next, StudioTime studioTime)
    {
        var date = studioTime.ToDisplay(next.StartUtc).ToString("ddd, d MMMM", CultureInfo.CurrentUICulture);
        return PersonShortName.Of(next.LeaderName) is { } leader ? $"{date} · {leader}" : date;
    }

    /// «ср, 14 жовтня · 19:00 · Марія Б.» — where no time column stands beside it.
    public static string DateTimeAndLeader(NextClass next, StudioTime studioTime)
    {
        var start = studioTime.ToDisplay(next.StartUtc);
        var when = $"{start.ToString("ddd, d MMMM", CultureInfo.CurrentUICulture)} · {start.ToString("HH:mm", CultureInfo.CurrentUICulture)}";
        return PersonShortName.Of(next.LeaderName) is { } leader ? $"{when} · {leader}" : when;
    }
}
