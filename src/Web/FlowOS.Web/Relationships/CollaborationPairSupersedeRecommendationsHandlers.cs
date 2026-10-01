// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Practitioner.Domain.Events;
using FlowOS.Modules.Relationships.Application.Commands;

namespace FlowOS.Web.Relationships;

// #6776 / TRC-COLLAB-RECOMMEND-001 — a pair that becomes a collaboration, by ANY route, closes every Open
// recommendation about it, so the recipient is never told to consider someone they already work with. Two events
// because the pair enters the live set two ways: an invitation lands (CollaborationInvited — either side may start,
// and a pending invitation already answers a recommendation) or one is accepted into Active (CollaborationActivated).
//
// Lives in the Web layer, the composition root, because Relationships must not reference Practitioner. Idempotent as
// IOutboxEventHandler requires: a redelivery finds no Open row for the pair and closes nothing.
public abstract class SupersedeCollaborationRecommendationsHandlerBase : IOutboxEventHandler
{
    private readonly IServiceScopeFactory _scopeFactory;

    protected SupersedeCollaborationRecommendationsHandlerBase(IServiceScopeFactory scopeFactory)
        => _scopeFactory = scopeFactory;

    public abstract string EventType { get; }

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<CollaborationPairPayload>(message.Payload);

        // Every member checked, not just the null literal: a MISSING field deserializes to a default that reads as a
        // real pair (Guid.Empty), and this handler would then quietly supersede nothing.
        if (payload?.TenantId is null || payload.PractitionerActorId is null)
            throw new InvalidOperationException("outbox.collaboration_pair_unreadable");

        using var scope = _scopeFactory.CreateScope();
        var supersede = scope.ServiceProvider.GetRequiredService<SupersedeCollaborationRecommendationsHandler>();
        await supersede
            .HandleAsync(
                new SupersedeCollaborationRecommendationsCommand(payload.TenantId.Value.Value, payload.PractitionerActorId.Value),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record CollaborationPairPayload(TenantId? TenantId, PlatformActorId? PractitionerActorId);
}

public sealed class CollaborationInvitedSupersedeRecommendationsHandler : SupersedeCollaborationRecommendationsHandlerBase
{
    public CollaborationInvitedSupersedeRecommendationsHandler(IServiceScopeFactory scopeFactory) : base(scopeFactory) { }

    public override string EventType => typeof(CollaborationInvited).FullName!;
}

public sealed class CollaborationActivatedSupersedeRecommendationsHandler : SupersedeCollaborationRecommendationsHandlerBase
{
    public CollaborationActivatedSupersedeRecommendationsHandler(IServiceScopeFactory scopeFactory) : base(scopeFactory) { }

    public override string EventType => typeof(CollaborationActivated).FullName!;
}
