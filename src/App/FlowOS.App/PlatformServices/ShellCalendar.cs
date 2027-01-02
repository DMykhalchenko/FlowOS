// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Scheduling;

namespace FlowOS.App.PlatformServices;

// A new event, filled in, in the phone's own calendar (#14103): the app asks for no access to the calendar, and the person saves the event there or does not.
// A phone with no calendar gets the page of Google Calendar in the browser.
public sealed class ShellCalendar(ShellBrowser browser) : IDeviceCalendar
{
    public async Task OpenAsync(CalendarEntry entry)
    {
        if (!await MainThread.InvokeOnMainThreadAsync(() => TryOpen(entry)))
            await browser.OpenAsync(new Uri(entry.GoogleHref), answersTheApp: false);
    }

#if ANDROID
    private static bool TryOpen(CalendarEntry entry)
    {
        if (Platform.CurrentActivity is not { } activity)
            return false;

        using var intent = new Android.Content.Intent(Android.Content.Intent.ActionInsert);
        intent.SetData(Android.Provider.CalendarContract.Events.ContentUri);
        intent.PutExtra(Android.Provider.CalendarContract.ExtraEventBeginTime, entry.StartUtc.ToUnixTimeMilliseconds());
        intent.PutExtra(Android.Provider.CalendarContract.ExtraEventEndTime, entry.EndUtc.ToUnixTimeMilliseconds());
        intent.PutExtra(Android.Provider.CalendarContract.IEventsColumns.Title, entry.Title);
        intent.PutExtra(Android.Provider.CalendarContract.IEventsColumns.EventLocation, entry.Place ?? string.Empty);
        intent.PutExtra(Android.Provider.CalendarContract.IEventsColumns.Description, entry.Description);
        try
        {
            activity.StartActivity(intent);
            return true;
        }
        catch (Android.Content.ActivityNotFoundException)
        {
            return false;
        }
    }
#else
    private static bool TryOpen(CalendarEntry entry) => false;
#endif
}
