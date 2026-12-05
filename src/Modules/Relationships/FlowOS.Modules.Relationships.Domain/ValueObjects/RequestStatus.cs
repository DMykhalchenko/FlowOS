// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

// Persisted as a STRING (#6232), so the numbers carry no storage meaning — they are written out anyway,
// per the append-only enum rule, so nobody has to know which kind of mapping this is to edit it safely.
public enum RequestStatus
{
    Open = 0,
    Acknowledged = 1,
    Declined = 2,
    Withdrawn = 3,
    Expired = 4,

    // The student booked a class they were told about (D52-X63q, #12147 layer 15).
    ClassBooked = 5,
}
