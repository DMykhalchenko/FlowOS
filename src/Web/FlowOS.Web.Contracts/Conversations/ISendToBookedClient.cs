// SPDX-License-Identifier: Apache-2.0
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Application;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using SchedulingSlotId = FlowOS.Modules.Scheduling.Domain.ValueObjects.ScheduleSlotId;

namespace FlowOS.Web.Conversations;

// One person who will receive the message, named for the people who may see names (the owner and administrators of the space).
public sealed record BookedRecipient(Guid ActorId, string Name);

// «Кому · N людей» (D24-C4). `WithAccount` receive the message in their own conversation; `WithoutAccount` are CRM clients with no account
// and receive nothing — there is no spare channel (D24-K3), so the sheet only counts them. `Recipients` is the list with names.
public sealed record BookedRecipientsView(int WithAccount, int WithoutAccount, IReadOnlyList<BookedRecipient> Recipients);

// `Sent` is the number of personal conversations that got the message; `Refused` the people it could not be written to, each with the
// domain's own key (`conversations.no_basis`, `conversations.participant_deleted`, …), never a name. `WithoutAccount` is repeated so the
// confirmation can say who did NOT get it.
public sealed record SendToBookedOutcome(int Sent, int WithoutAccount, IReadOnlyList<string> Refused);

// #7451 (A7/D24-C4/K3/K7). «Написати записаним»: ONE action from a class's sheet, N personal conversations. A composition in Web — the booked people
// come from Booking, who has an account from CRM, and each message is an ordinary `SendMessage` as the SPACE into that person's own
// conversation, so they never see each other and their replies arrive in the same personal threads.
//
// Only the owner and administrators of the space, and the leader of THAT class (DEC-416), may ask, for a class of that space: anyone else,
// and a class that is not the space's, is the same NotFound (INV-PRIV-003). That is also the whole of «the names go to nobody else» — the
// names are not on any other path.
//
// Resolved per operation from a fresh scope (ADR-0014, #2453); each send runs in its OWN scope, so a person it cannot be written to (no
// basis, an erased account) never leaves a half-failed context behind for the next one.
public interface ISendToBookedClient
{
    Task<ConversationsResult<BookedRecipientsView>> PreviewAsync(Guid actorId, Guid tenantId, Guid slotId, CancellationToken cancellationToken);

    Task<ConversationsResult<SendToBookedOutcome>> SendAsync(
        Guid actorId, Guid tenantId, Guid slotId, string? text, CancellationToken cancellationToken);
}
