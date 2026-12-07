// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.Taxonomy;

// D52-X25/X26 — the types a person switches on and off for push (board NotifTypes). Not persisted yet, so the numbering is not load-bearing.
public enum PushEventType
{
    Reminder = 1,
    Booking = 2,
    Payment = 3,
    ClassChanges = 4,
    Cancellation = 5,
    Roster = 6,
    StudentPayment = 7,
    // D52-X63r (#12147): a class that matches the person's «Шукаю» request.
    SeekMatch = 8,
    // D52-X63d (#12156): a space looks for a teacher of the person's discipline in their city.
    SpaceSeek = 9,
    // D52-X63u (#12320): a hall that fits the person's «Шукаю зал» request exists, or a host offered one.
    HallSeek = 10,
}
