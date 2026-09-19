// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Localization;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Feed;

// Shared by FeedPage (NewStudents rows) and StudentDetail (#2417) — was duplicated inline in
// FeedPage.razor before the detail sheet needed the same formatting.
internal static class RelativeDateFormatter
{
    public static string RelativeDay(DateTimeOffset dt, StudioTime studioTime)
    {
        var days = (DateTimeOffset.UtcNow - dt).TotalDays;
        return days switch
        {
            < 1 => AdminText.Get("RelativeDay.Today"),
            < 2 => AdminText.Get("RelativeDay.Yesterday"),
            < 7 => string.Format(CultureInfo.CurrentCulture, AdminText.Get("RelativeDay.DaysAgo"), (int)days),
            < 14 => AdminText.Get("RelativeDay.WeekAgo"),
            < 30 => string.Format(CultureInfo.CurrentCulture, AdminText.Get("RelativeDay.WeeksAgo"), (int)(days / 7)),
            _ => studioTime.ToDisplay(dt).ToString("d MMM"),
        };
    }
}
