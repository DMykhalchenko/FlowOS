// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Payments.Application.Commands;

namespace FlowOS.Web.Payments;

// #8074 (DEC-455) — a studio's reward rule gave a client a discount; this is its fulfilment, a coupon in Payments. Web may hold both Gamification's
// event and Payments' command. Idempotent on the grant (the command), safe under at-least-once delivery.
public sealed class DiscountCouponOnRewardRuleGrantedHandler : IOutboxEventHandler
{
    private readonly IssueDiscountCouponHandler _issue;

    public DiscountCouponOnRewardRuleGrantedHandler(IssueDiscountCouponHandler issue) => _issue = issue;

    public string EventType => typeof(FlowOS.Modules.Gamification.Domain.Events.RuleDiscountGranted).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<RuleDiscountGrantedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.discount_granted_unreadable");

        if (payload.TenantId is null || payload.GrantId is null || payload.Subject is null || payload.Percent < 1)
            throw new InvalidOperationException("outbox.discount_granted_unreadable");

        await _issue.HandleAsync(
                new IssueDiscountCouponCommand(
                    new TenantId(payload.TenantId.Value), payload.Subject.Id, payload.Percent, payload.GrantId.Value),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record RuleDiscountGrantedPayload(GuidValue? TenantId, GuidValue? GrantId, SubjectValue? Subject, int Percent);

    private sealed record GuidValue(Guid Value);

    private sealed record SubjectValue(Guid Id);
}
