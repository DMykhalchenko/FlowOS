// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Application.Queries;

namespace FlowOS.Web.SEO;

// The classes a crawler is shown: open, and starting inside the window. ONE definition — the structured data of a page and the visibility checklist (#9982) count the same classes.
public static class PublicClassWindow
{
    public static readonly TimeSpan EventWindow = TimeSpan.FromDays(14);

    public static IEnumerable<PublicClassSlot> Upcoming(IEnumerable<PublicClassSlot> slots, DateTimeOffset nowUtc) =>
        slots.Where(s => s.Status == PublicClassStatus.Open && s.StartUtc >= nowUtc && s.StartUtc <= nowUtc + EventWindow);
}
