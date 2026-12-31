// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Feed;

/// <summary>The window of a person's calendar. <paramref name="Creates"/>: they teach or host, so the calendar offers «Створити заняття».</summary>
public sealed record MyCalendar(bool Creates, IReadOnlyList<CalendarClass> Classes);
