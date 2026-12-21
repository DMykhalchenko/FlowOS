// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// #8163 / C7 (D13, DEC-207 — «Роль» is a calendar category, not a mode): the viewer's relation to a calendar event — what the dot under a date and the legend
// «● викладаю · ■ мій простір · ○ відвідую» say. Not CalendarEventSource (whose event it is: own or a followed teacher's / studio's) — a person's own class is
// taught, held by their space, or attended; a followed class that is not booked has no role. Values are written out so the numbering is visible; the enum is never persisted.
public enum CalendarEventRole
{
    Teaching = 0,
    OwnSpace = 1,
    Attending = 2,
    // 22m / DEC-377 — a class of someone the viewer follows and has no other relation to: the filter value «Стежу», off by default, a dashed hollow dot and the word «стежу».
    Following = 3,
}
