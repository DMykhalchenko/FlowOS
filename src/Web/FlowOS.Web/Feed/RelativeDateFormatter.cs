// SPDX-License-Identifier: Apache-2.0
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
            < 1 => "сьогодні",
            < 2 => "учора",
            < 7 => $"{(int)days} дн тому",
            < 14 => "тиждень тому",
            < 30 => $"{(int)(days / 7)} тиж тому",
            _ => studioTime.ToDisplay(dt).ToString("d MMM"),
        };
    }
}
