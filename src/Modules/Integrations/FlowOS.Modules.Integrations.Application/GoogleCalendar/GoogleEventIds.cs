// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.GoogleCalendar;

// DEC-406 (#10259) — the Google Calendar event id of a class, derived from the class's own id. Calendar accepts a client-chosen `id` in events.insert (base32hex: a–v and 0–9, 5–1024 characters)
// and answers a second insert under it with 409 instead of making a duplicate. A Google Meet class has its event made BEFORE the class, under the id the class will be born with; the class's own
// calendar push inserts under the same id, so the two can never both succeed. The 32 hex digits of a Guid are all within base32hex.
public static class GoogleEventIds
{
    public static string ForSlot(Guid slotId) => slotId.ToString("N");
}
