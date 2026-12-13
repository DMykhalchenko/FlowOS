// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Conversations.Application;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;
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

public sealed class SendToBookedClient : ISendToBookedClient
{
    // A class is a handful of people; this is a stop for a mistake, not a feature.
    public const int MaxRecipients = 500;

    private readonly IServiceScopeFactory _scopeFactory;

    public SendToBookedClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<ConversationsResult<BookedRecipientsView>> PreviewAsync(
        Guid actorId, Guid tenantId, Guid slotId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var view = await ReadAsync(scope.ServiceProvider, actorId, tenantId, slotId, cancellationToken).ConfigureAwait(false);
        return view is null ? ConversationsResult<BookedRecipientsView>.NotFound() : ConversationsResult<BookedRecipientsView>.Success(view);
    }

    public async Task<ConversationsResult<SendToBookedOutcome>> SendAsync(
        Guid actorId, Guid tenantId, Guid slotId, string? text, CancellationToken cancellationToken)
    {
        BookedRecipientsView? view;
        bool asLeader;
        await using (var scope = _scopeFactory.CreateAsyncScope())
        {
            view = await ReadAsync(scope.ServiceProvider, actorId, tenantId, slotId, cancellationToken).ConfigureAwait(false);
            asLeader = view is not null
                && !await scope.ServiceProvider.GetRequiredService<ISpaceAuthority>()
                    .IsOwnerOrAdminAsync(new PlatformActorId(actorId), new TenantId(tenantId), cancellationToken).ConfigureAwait(false);
        }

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

        if (view.Recipients.Count > MaxRecipients)
            return ConversationsResult<SendToBookedOutcome>.Refused(DomainErrorCodes.Conversations.TooManyRecipients);

        var author = new PlatformActorId(actorId);
        var space = ConversationParty.Space(new TenantId(tenantId));
        // DEC-416: the leader writes as the space only for THIS class, and the class is what lets Conversations tell the broadcast from any other write.
        MessageContext? context = asLeader ? new MessageContext(PartyAccess.ClassContextKind, slotId) : null;
        var sent = 0;
        var refused = new List<string>();

        foreach (var recipient in view.Recipients)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            try
            {
                await scope.ServiceProvider.GetRequiredService<SendMessageHandler>()
                    .HandleAsync(
                        new SendMessageCommand(author, space, ConversationParty.Person(new PlatformActorId(recipient.ActorId)), text, context),
                        cancellationToken)
                    .ConfigureAwait(false);
                sent++;
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                refused.Add(ex.Message);
            }
        }

        return ConversationsResult<SendToBookedOutcome>.Success(new SendToBookedOutcome(sent, view.WithoutAccount, refused));
    }

    // null is NotFound: the class is not the space's, or the person is neither an owner/administrator of the space nor the leader of THIS class
    // (DEC-416) — a leader of another class of the same space is the same NotFound.
    private static async Task<BookedRecipientsView?> ReadAsync(
        IServiceProvider sp, Guid actorId, Guid tenantId, Guid slotId, CancellationToken cancellationToken)
    {
        var tenant = new TenantId(tenantId);
        var actor = new PlatformActorId(actorId);

        var slot = await sp.GetRequiredService<IScheduleSlotRepository>()
            .FindAsync(new SchedulingSlotId(slotId), tenant, cancellationToken).ConfigureAwait(false);
        if (slot is null)
            return null;

        var leadsThisClass = (slot.Owner.Kind == SlotOwnerKind.Practitioner && slot.Owner.Id == actor.Value)
            || await sp.GetRequiredService<IsActorSlotInstructorHandler>()
                .HandleAsync(new IsActorSlotInstructorQuery(new SchedulingSlotId(slotId), actor), cancellationToken).ConfigureAwait(false);

        if (!await sp.GetRequiredService<ISpaceAuthority>().IsOwnerOrAdminAsync(actor, tenant, cancellationToken).ConfigureAwait(false)
            && !leadsThisClass)
            return null;

        // #7673 (R3, R6, D52-X10) — the names of a confidential class are the leader's: the space gets neither a list nor a count of who could be written to, the same NotFound as for a stranger, and writes through the leader.
        if (slot.IsConfidential && !leadsThisClass)
            return null;

        // #7680 (DEC-355 item 6) — a renter's class in the hall: its students are the renter's, so the owner of the hall has no list to write to and no names (the same NotFound).
        if (!leadsThisClass && FlowOS.Web.Booking.ClassRosterClient.IsRentedClass(slot, sp))
            return null;

        // Only people who HOLD a seat: a confirmed booking by a CRM client. A requested or cancelled one is not «записаний».
        var bookings = await sp.GetRequiredService<IBookingRepository>()
            .GetBySlotAsync(tenant, new BookingSlotId(slotId), cancellationToken).ConfigureAwait(false);
        var clientIds = bookings
            .Where(b => b.Status == BookingStatus.Confirmed && b.SubjectKind == BookingSubjectKind.Client)
            .Select(b => new CrmClientId(b.SubjectId))
            .Distinct()
            .ToList();

        var clients = clientIds.Count == 0
            ? []
            : await sp.GetRequiredService<IClientRepository>().GetByIdsAsync(tenant, clientIds, cancellationToken).ConfigureAwait(false);

        // One person is at most one client of a space (uq_clients_tenant_linked_actor), so a linked client IS the recipient — no grouping.
        var withAccount = clients
            .Where(c => c.LinkedActorId is not null)
            .Select(c => new BookedRecipient(c.LinkedActorId!.Value.Value, NameOf(c)))
            .OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        return new BookedRecipientsView(withAccount.Count, clients.Count(c => c.LinkedActorId is null), withAccount);
    }

    private static string NameOf(Modules.CRM.Domain.Aggregates.Client client) =>
        $"{client.FirstName} {client.LastName}".Trim();
}
