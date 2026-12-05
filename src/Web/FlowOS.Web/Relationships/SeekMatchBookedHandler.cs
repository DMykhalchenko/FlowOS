// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;

namespace FlowOS.Web.Relationships;

/// <summary>
/// D52-X63q (5) — a booking on a class the person was told about closes the «Шукаю» request that class answered, and its row of «Потребує дії».
/// A booking on another date of the same series counts. Not gated by the flag: closing leaves nothing stuck when it is turned off.
/// </summary>
internal sealed class SeekMatchBookedHandler(
    ISeekMatchNoticeRepository notices,
    ISessionInterestRequestRepository requests,
    ISlotOfferReader offers,
    IClientRepository clients,
    ResolveActionItemsHandler resolve,
    TimeProvider clock) : IOutboxEventHandler
{
    public string EventType => typeof(BookingCreated).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<Payload>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        if (await PersonOfAsync(payload, cancellationToken).ConfigureAwait(false) is not { } person)
            return;

        var told = (await notices.GetOfStudentAsync(person, cancellationToken).ConfigureAwait(false)).SelectMany(n => n.Items).ToList();
        if (told.Count == 0)
            return;

        var booked = (await offers.GetAsync([payload.SlotId.Value], cancellationToken).ConfigureAwait(false)).SingleOrDefault();
        var matched = told.Where(i => i.Offer == (booked?.Offer ?? payload.SlotId.Value)).ToList();
        if (matched.Count == 0)
            return;

        var now = clock.GetUtcNow();
        foreach (var item in matched)
        {
            var request = await requests.FindAsync(item.Request, cancellationToken).ConfigureAwait(false);
            // A redelivery, or a request already withdrawn or expired, has nothing to close.
            if (request is { Status: RequestStatus.Open })
            {
                request.CloseByBooking(payload.SlotId.Value, now);
                await requests.TrySaveConcurrentlyAsync(request, cancellationToken).ConfigureAwait(false);
            }

            await resolve.HandleAsync(
                new ResolveActionItemsCommand(
                    ActionItemType.SeekMatch, ActionItemSubjectKind.Slot, item.SlotId, now,
                    RecipientRef: RecipientRef.ForActor(person.Value).ToString()),
                cancellationToken).ConfigureAwait(false);
        }
    }

    // The account behind the booking: the person's own, or the one a studio's client card is linked to.
    private async Task<PlatformActorId?> PersonOfAsync(Payload payload, CancellationToken cancellationToken)
    {
        if (payload.Subject is { Kind: BookingSubjectKind.PlatformActor } subject)
            return PlatformActorId.From(subject.Id);

        if (payload.TenantId is not { } tenant || payload.ClientId is not { } client)
            return null;

        return (await clients.FindAsync(new FlowOS.Modules.CRM.Domain.ValueObjects.ClientId(client.Value), new TenantId(tenant.Value), cancellationToken).ConfigureAwait(false))?.LinkedActorId;
    }

    // The event's own shape, as JSON. Value objects serialise as { "Value": "<guid>" }.
    private sealed record Payload(GuidValue? TenantId, GuidValue? ClientId, GuidValue SlotId, SubjectPayload? Subject = null);

    private sealed record SubjectPayload(BookingSubjectKind Kind, Guid Id);

    private sealed record GuidValue(Guid Value);
}
