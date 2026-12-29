// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.CRM.Domain.ValueObjects;

// How a person came to be on a studio's list (DEC-277 D27-S1, the tag «Звідки»). Persisted as a STRING, so a later
// value (the membership purchase, the import) is appended without renumbering anything. A client with no origin
// recorded is not a failure: the rows that predate the field have none, and the list draws no chip for them.
public enum ClientOrigin
{
    // «запис» — the person booked a class themselves (the platform participant, ResolveOrCreateLinked).
    Booking,
    // «ведучий за телефоном» — the conductor added the person at the door by phone (#6362).
    ConductorPhone,
    // «гість» — a person with no account: the widget or /s without registration, or the anonymous walk-in.
    Guest,
    // «вручну» — the host typed the person in (CreateClientCommand).
    Manual,
    // «абонемент» — the person bought a membership before ever booking (MembershipPurchaseClient).
    Membership,
    // «імпорт» — the host brought the person in from a file or a pasted table (DEC-277 D27-S1, the student import of #10255).
    Import,
    // «план» — the person started one of the studio's published learning plans before ever booking (D52-J, #12528).
    LearningPlan,
    // «магазин» — the person ordered a product on the studio's public shop before ever booking (#13749).
    Shop,
}
