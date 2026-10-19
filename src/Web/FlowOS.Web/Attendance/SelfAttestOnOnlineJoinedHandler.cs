// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using BookingSubjectKind = FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind;
using FlowOS.Modules.CRM.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Attendance;

// #7369 (DEC-233) — opening an online class through FlowOS IS the participant's self-attestation. Booking publishes
// OnlineJoined (#7368); this consumer writes the self-attested presence on the participant's expected part, so no
// closing form has to be reached for a person who demonstrably went in. The host's switch still overrides it, and
// opening the link anywhere outside FlowOS never reaches here, so it never creates evidence.
//
// Web composes it because Booking's subject (a CRM client or a platform actor) and Attendance's TrustSubjectRef
// meet only at the composition root (#1904). The event carries no meeting link (DEC-163 item 4) and neither does this.
//
// A consumer that throws poisons the message for every co-subscriber, so every state it can decline is a return:
// no occurrence yet, no expected part, a sealed class, a redelivery, a part the host already marked absent —
// SelfAttestFromOnlineJoinHandler answers all of them with false. Only an unreadable payload is a failure.
public sealed class SelfAttestOnOnlineJoinedHandler : IOutboxEventHandler
{
    private readonly SelfAttestFromOnlineJoinHandler _selfAttest;
    private readonly IClientRepository _clients;
    private readonly ILogger<SelfAttestOnOnlineJoinedHandler> _logger;

    public SelfAttestOnOnlineJoinedHandler(
        SelfAttestFromOnlineJoinHandler selfAttest, IClientRepository clients, ILogger<SelfAttestOnOnlineJoinedHandler> logger)
    {
        _selfAttest = selfAttest;
        _clients = clients;
        _logger = logger;
    }

    public string EventType => typeof(FlowOS.Modules.Booking.Domain.Events.OnlineJoined).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<OnlineJoinedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.online_joined_unreadable");

        TenantId? tenantId = payload.TenantId is { } t ? new TenantId(t.Value) : null;

        var self = await ResolveSelfAsync(tenantId, payload.Subject, cancellationToken).ConfigureAwait(false);
        if (self is null)
        {
            // Declined, not failed (a throw would poison co-subscribers) — but not silent either: a mapping gap must be findable.
            _logger.LogWarning(
                "OnlineJoined for slot {SlotId}: no participant subject could be resolved from {Kind} {SubjectId}; no presence written.",
                payload.SlotId.Value, payload.Subject.Kind, payload.Subject.Id);
            return;
        }

        await _selfAttest
            .HandleAsync(
                new SelfAttestFromOnlineJoinCommand(tenantId, new SlotId(payload.SlotId.Value), self.Value, payload.JoinedAtUtc),
                cancellationToken)
            .ConfigureAwait(false);
    }

    // The same two-way mapping the walk-in path uses: a person with a platform account is their PlatformActor,
    // a client with none is the tenant-local surrogate (DEC-057). A platform subject (a class with no studio) is
    // already the actor.
    private async Task<TrustSubjectRef?> ResolveSelfAsync(TenantId? tenantId, SubjectPayload subject, CancellationToken cancellationToken)
    {
        if (subject.Kind == BookingSubjectKind.PlatformActor)
            return TrustSubjectRef.From(new PlatformActorId(subject.Id));

        if (tenantId is not { } tenant)
            return null;

        var client = await _clients.FindAsync(new FlowOS.Modules.CRM.Domain.ValueObjects.ClientId(subject.Id), tenant, cancellationToken)
            .ConfigureAwait(false);
        if (client is null)
            return null;

        return client.LinkedActorId is { } actor
            ? TrustSubjectRef.From(new PlatformActorId(actor.Value))
            : TrustSubjectRef.From(tenant, new ClientId(subject.Id));
    }

    private sealed record OnlineJoinedPayload(GuidValue? TenantId, SubjectPayload Subject, GuidValue SlotId, DateTimeOffset JoinedAtUtc);

    private sealed record SubjectPayload(BookingSubjectKind Kind, Guid Id);

    private sealed record GuidValue(Guid Value);
}
