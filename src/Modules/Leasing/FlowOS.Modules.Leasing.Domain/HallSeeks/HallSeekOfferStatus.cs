// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Leasing.Domain.HallSeeks;

// Stored as its NAME, so a value added later needs no migration and no renumbering. Offered is the only live one: the teacher's answer
// (Booked, Declined) and the request moving on without it (Closed: another offer was booked, or the request ended) are all final.
public enum HallSeekOfferStatus
{
    Offered,
    Booked,
    Declined,
    Closed,
}
