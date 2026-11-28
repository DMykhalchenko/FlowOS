// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Conversations.Application;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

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

public sealed class OwnClassBroadcastClient : IOwnClassBroadcastClient
{
    private const string Confirmed = "Confirmed";

    private readonly IServiceScopeFactory _scopeFactory;

    public OwnClassBroadcastClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<ConversationsResult<BookedRecipientsView>> PreviewAsync(Guid actorId, Guid slotId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var view = await ReadAsync(scope.ServiceProvider, actorId, slotId, cancellationToken).ConfigureAwait(false);
        return view is null ? ConversationsResult<BookedRecipientsView>.NotFound() : ConversationsResult<BookedRecipientsView>.Success(view);
    }

    public async Task<ConversationsResult<SendToBookedOutcome>> SendAsync(Guid actorId, Guid slotId, string? text, CancellationToken cancellationToken)
    {
        BookedRecipientsView? view;
        await using (var scope = _scopeFactory.CreateAsyncScope())
            view = await ReadAsync(scope.ServiceProvider, actorId, slotId, cancellationToken).ConfigureAwait(false);

        if (view is null)
            return ConversationsResult<SendToBookedOutcome>.NotFound();

        // One answer for an empty or too-long text, before anybody is written to — not the same refusal N times.
        try
        {
            _ = MessageText.Create(text);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return ConversationsResult<SendToBookedOutcome>.Refused(ex.Message);
        }

        if (view.Recipients.Count > SendToBookedClient.MaxRecipients)
            return ConversationsResult<SendToBookedOutcome>.Refused(DomainErrorCodes.Conversations.TooManyRecipients);

        var author = new PlatformActorId(actorId);
        var herself = ConversationParty.Person(author);
        var context = new MessageContext(PartyAccess.ClassContextKind, slotId);
        var sent = 0;
        var refused = new List<string>();

        foreach (var recipient in view.Recipients)
        {
            // Each send in its own scope: a person it cannot be written to leaves no half-failed context behind for the next one.
            await using var scope = _scopeFactory.CreateAsyncScope();
            try
            {
                await scope.ServiceProvider.GetRequiredService<SendMessageHandler>()
                    .HandleAsync(new SendMessageCommand(author, herself, ConversationParty.Person(new PlatformActorId(recipient.ActorId)), text, context), cancellationToken)
                    .ConfigureAwait(false);
                sent++;
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                refused.Add(ex.Message);
            }
        }

        return ConversationsResult<SendToBookedOutcome>.Success(new SendToBookedOutcome(sent, 0, refused));
    }

    // null is NotFound. Only people who HOLD a seat — a confirmed booking — are «записані»; a requested or cancelled one is not.
    private static async Task<BookedRecipientsView?> ReadAsync(IServiceProvider sp, Guid actorId, Guid slotId, CancellationToken cancellationToken)
    {
        var slot = await sp.GetRequiredService<IScheduleSlotRepository>().FindByIdAsync(new ScheduleSlotId(slotId), cancellationToken).ConfigureAwait(false);
        if (slot is null || !OwnClass.IsOf(slot, new PlatformActorId(actorId), sp.GetRequiredService<IReleaseFlagGate>())
            || slot.Status is ScheduleSlotStatus.Draft or ScheduleSlotStatus.Cancelled)
            return null;

        var entries = await sp.GetRequiredService<GetVenuelessClassRosterHandler>()
            .HandleAsync(new GetVenuelessClassRosterQuery(new BookingSlotId(slotId), slot.TenantId), cancellationToken).ConfigureAwait(false);

        var students = sp.GetRequiredService<FlowOS.Web.Student.IStudentClient>();
        var recipients = new List<BookedRecipient>();
        foreach (var actor in entries.Where(e => e.Status == Confirmed).Select(e => e.ParticipantActorId).Distinct())
        {
            var name = (await students.GetOwnProfileAsync(new PlatformActorId(actor), cancellationToken).ConfigureAwait(false))?.DisplayName?.Trim() ?? string.Empty;
            recipients.Add(new BookedRecipient(actor, name));
        }

        recipients.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name));
        return new BookedRecipientsView(recipients.Count, 0, recipients);
    }
}
