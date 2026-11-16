// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Web.Memberships;

// #7400 (DEC-248 item 6) — a studio's reward rule gave a client a free class; this is its fulfilment, a membership of that many visits in
// Memberships. Web is the composition root, so it may hold both Gamification's event and Memberships' command. Idempotent on the grant (the
// command), safe under at-least-once delivery. The consumption and the restore on a cancellation are the existing booking path's.
public sealed class FreeClassMembershipOnRewardRuleGrantedHandler : IOutboxEventHandler
{
    private readonly CreateFreeClassMembershipFromRewardHandler _create;
    private readonly TimeProvider _clock;

    public FreeClassMembershipOnRewardRuleGrantedHandler(CreateFreeClassMembershipFromRewardHandler create, TimeProvider clock)
    {
        _create = create;
        _clock = clock;
    }

    public string EventType => typeof(FlowOS.Modules.Gamification.Domain.Events.RuleFreeClassGranted).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<RuleFreeClassGrantedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.free_class_granted_unreadable");

        if (payload.TenantId is null || payload.GrantId is null || payload.Subject is null || payload.Visits < 1)
            throw new InvalidOperationException("outbox.free_class_granted_unreadable");

        await _create.HandleAsync(
                new CreateFreeClassMembershipFromRewardCommand(
                    new TenantId(payload.TenantId.Value), new MembershipClientId(payload.Subject.Id),
                    payload.GrantId.Value, payload.Visits, _clock.GetUtcNow()),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record RuleFreeClassGrantedPayload(GuidValue? TenantId, GuidValue? GrantId, SubjectValue? Subject, int Visits);

    private sealed record GuidValue(Guid Value);

    private sealed record SubjectValue(Guid Id);
}
