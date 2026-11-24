// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.Taxonomy;

// D52-X32 — the four sounds of an event that reaches a person while FlowOS is open. The sound's synthesis is the client's (sounds.js); this is only WHICH one a matter has.
public enum EventSound
{
    Payment = 1,
    Message = 2,
    Booking = 3,
    Attention = 4,
}
