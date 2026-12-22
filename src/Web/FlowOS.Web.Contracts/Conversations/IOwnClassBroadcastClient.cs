// SPDX-License-Identifier: Apache-2.0
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Application;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;

namespace FlowOS.Web.Conversations;

// #11577 layer 2 (D52-X43, boards EventOwnerSolo / Broadcast) — «Розсилка» of the teacher whose class has NO studio. SendToBookedClient cannot answer it: it speaks AS A SPACE to CRM clients, and such a class has
// neither a space nor clients — the people booked are platform actors. So the teacher writes as HERSELF, one personal conversation per person (the same `SendMessage` as every other message), and the people
// are the confirmed bookings of the actor-keyed roster. Whether a person can be written to is Conversations' own answer on every send (`WriteBasisPolicy`: an open teacher–student edge, which a booking on
// a class with no studio creates, DEC-118 / #5160); a person it refuses is counted in `Refused`, never named.
//
// Only the class's own owner may ask (OwnClass: also a class in a rented hall, #11698, where they still write as themselves, never as the studio); anyone else, a studio's class, a draft and a cancelled one are
// the same NotFound, so it never confirms that the class has people.
public interface IOwnClassBroadcastClient
{
    Task<ConversationsResult<BookedRecipientsView>> PreviewAsync(Guid actorId, Guid slotId, CancellationToken cancellationToken);

    Task<ConversationsResult<SendToBookedOutcome>> SendAsync(Guid actorId, Guid slotId, string? text, CancellationToken cancellationToken);
}
