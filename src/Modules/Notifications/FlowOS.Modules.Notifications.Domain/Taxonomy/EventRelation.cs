// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.Taxonomy;

// D52-X25 — who a person is to an event decides what they are told, not their account role. The numbering is the strength: a person with two
// relations gets ONE notification, in the text of the stronger (D22-R4, one matter = one notification). Not persisted.
public enum EventRelation
{
    // «Записаний» — the student booked on the class.
    Attends = 1,

    // «Приймаю» — the host of the space where the class takes place.
    Hosts = 2,

    // «Веду» — the leader of the class; for an event with no venue, its owner.
    Leads = 3,
}
