// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Scheduling;

/// <summary>The calendar of the phone the app runs on (#14103). The site has none: there the person picks a calendar from a list.</summary>
public interface IDeviceCalendar
{
    /// <summary>Opens a new event, filled in, in the person's own calendar. It is saved only if they save it.</summary>
    Task OpenAsync(CalendarEntry entry);
}
